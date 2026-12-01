#!/usr/bin/env python3
"""Serve the Imagineer bot on the exhibit LAN using the Mac's local Ollama."""
import argparse
import json
import os
import re
import shutil
import signal
import socketserver
import subprocess
import tempfile
import threading
import time
import urllib.request

PORT = 18744
MODEL = "gemma4:e4b-mlx"
PROBE = b"IMAGINEER_BOT_1"
SYSTEM = {
    "move": ("너는 카드 대전 봇이다. 후보 계획 중 하나를 골라라. 우선순위는 확정 승리, "
             "다음 상대 기본 공격 생존, 필드 유지와 영웅 피해다. 상대 추가 카드는 예측하지 않는다. "
             "후보 영문 ID 한 글자만 답해라."),
    "speech": ("너는 사람과 카드 대전 중인 봇이다. 사건 속 '나'는 너, '상대'는 사람이다. "
               "이미 일어난 사건에 주어진 의도로 반응해라. 한국어 존댓말 한 문장, 최대 18자. "
               "'어머', '정말', 숫자, 카드 이름, 계획, 비난은 빼라. 직전 대사와 첫 구절을 다르게. 대사만 출력."),
}
REPORTS = {"move_applied": "행동 적용", "speech_shown": "대사 표시"}
CHOICE = re.compile(r"(?m)^([A-F]) ([^\r\n]+)")
LOG_LOCK = threading.Lock()


def log_entry(title, *sections):
    lines = []
    for section in sections:
        for line in section.splitlines():
            lines.append("  " + "".join(char for char in line if char.isprintable()))
    with LOG_LOCK:
        print("\n".join([f"[{time.strftime('%H:%M:%S')}] {title}", *lines]), flush=True)


def api(base, path, body=None, timeout=35):
    request = urllib.request.Request(
        base + path, None if body is None else json.dumps(body).encode("utf-8"),
        {"Content-Type": "application/json"})
    with urllib.request.urlopen(request, timeout=timeout) as response:
        return json.load(response)


def ollama_endpoint(log):
    for port in (11434, 11435):
        base = f"http://127.0.0.1:{port}"
        try:
            api(base, "/api/version", timeout=0.5)
            return base, None
        except (OSError, ValueError):
            pass
    executable = shutil.which("ollama")
    for alternative in ("/opt/homebrew/bin/ollama", "/usr/local/bin/ollama",
                        "/Applications/Ollama.app/Contents/Resources/ollama"):
        if not executable and os.access(alternative, os.X_OK):
            executable = alternative
    if not executable:
        raise RuntimeError("Ollama 실행 파일을 찾을 수 없습니다.")
    process = subprocess.Popen(
        [executable, "serve"], stdout=log, stderr=log,
        env={**os.environ, "OLLAMA_HOST": "127.0.0.1:11435", "OLLAMA_NO_CLOUD": "1", "OLLAMA_NOPRUNE": "1"})
    return "http://127.0.0.1:11435", process


class Inference:
    def __init__(self, base):
        self.base = base
        self.slot = threading.Lock()

    def warm(self):
        with self.slot:
            for _ in range(50):
                try:
                    api(self.base, "/api/version", timeout=0.5)
                    break
                except (OSError, ValueError):
                    time.sleep(0.2)
            try:
                api(self.base, "/api/generate", {"model": MODEL, "keep_alive": "10m", "stream": False,
                                                  "options": {"num_ctx": 2048}})
                print("E4B 준비 완료", flush=True)
            except (OSError, ValueError) as error:
                print(f"E4B 준비 실패 · Quest는 랜덤으로 진행하고 다음 요청부터 재시도합니다. {error}", flush=True)

    def ask(self, kind, prompt):
        if not self.slot.acquire(blocking=False):
            return None
        try:
            response = api(self.base, "/api/chat", {
                "model": MODEL, "stream": False, "think": False, "keep_alive": "10m",
                "options": {"temperature": 0, "num_predict": 32, "num_ctx": 2048},
                "messages": [{"role": "system", "content": SYSTEM[kind]}, {"role": "user", "content": prompt}],
            })
            return response["message"]["content"].strip()
        except (OSError, ValueError, KeyError, AttributeError):
            return None
        finally:
            self.slot.release()


class Discover(socketserver.BaseRequestHandler):
    def handle(self):
        data, sock = self.request
        if data == PROBE:
            sock.sendto(PROBE, self.client_address)


class Request(socketserver.StreamRequestHandler):
    def handle(self):
        self.connection.settimeout(3)
        reply = "ERR"
        try:
            raw = self.rfile.readline(8193)
            if not raw.endswith(b"\n") or len(raw) > 8192:
                return
            request = json.loads(raw)
            kind, prompt = request.get("kind"), request.get("prompt")
            if not isinstance(prompt, str) or not 0 < len(prompt) <= (2400 if kind == "move" else 400):
                return
            if kind in REPORTS:
                log_entry(REPORTS[kind], prompt)
                reply = "OK logged"
                return
            if kind not in SYSTEM:
                return

            start = time.monotonic()
            answer = self.server.inference.ask(kind, prompt)
            duration = f"{time.monotonic() - start:.2f}초"
            if kind == "move":
                choices = dict(CHOICE.findall(prompt))
                field = CHOICE.split(prompt, maxsplit=1)[0].rstrip()
                if answer in choices:
                    reply = "OK " + answer
                    plan = choices[answer].partition(" | ")[0]
                    outcome = f"선택한 계획: {answer} · {plan}"
                else:
                    outcome = "선택한 계획: 응답 없음 또는 후보와 불일치"
                log_entry(f"모델 행동 요청 · {duration}", field, outcome)
            else:
                accepted = answer and len(answer) <= 18 and "\n" not in answer and "\r" not in answer
                if accepted:
                    reply = "OK " + answer
                outcome = f"생성한 대사: {answer}" if accepted else "생성한 대사: 유효한 응답 없음"
                log_entry(f"모델 대사 요청 · {duration}", prompt, outcome)
        except (ValueError, TypeError, AttributeError, OSError):
            pass
        finally:
            try:
                self.wfile.write((reply + "\n").encode("utf-8"))
            except OSError:
                pass


class TcpServer(socketserver.ThreadingTCPServer):
    allow_reuse_address = True
    daemon_threads = True


class UdpServer(socketserver.ThreadingUDPServer):
    allow_reuse_address = True
    daemon_threads = True


def stop_service(*_):
    raise KeyboardInterrupt


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--bind", default="0.0.0.0", help="LAN IPv4 interface")
    args = parser.parse_args()
    signal.signal(signal.SIGTERM, stop_service)
    with TcpServer((args.bind, PORT), Request) as tcp, UdpServer((args.bind, PORT), Discover) as udp, tempfile.TemporaryFile() as log:
        base, owned_process = ollama_endpoint(log)
        tcp.inference = Inference(base)
        threading.Thread(target=udp.serve_forever, daemon=True).start()
        threading.Thread(target=tcp.inference.warm, daemon=True).start()
        print(f"Imagineer 봇 호스트 · {args.bind}:{PORT} (TCP/UDP) · Ctrl+C로 종료", flush=True)
        try:
            tcp.serve_forever()
        except KeyboardInterrupt:
            pass
        finally:
            udp.shutdown()
            if owned_process and owned_process.poll() is None:
                owned_process.terminate()
                try:
                    owned_process.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    owned_process.kill()
                    owned_process.wait()


if __name__ == "__main__":
    main()
