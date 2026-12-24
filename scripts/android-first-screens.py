#!/usr/bin/env python3
"""Walks the wallet app's first screens on a running emulator (called by android-emulator-smoke.sh, SRS AT-136 to AT-139).

No VNTI service runs there. A stand-in on the home service's port (5101, Jamaica) keeps the request waiting and then
hangs up: first the waiting screen, then the error page. Usage: android-first-screens.py <output-dir>
"""
import re
import socket
import subprocess
import sys
import threading
import time
import xml.etree.ElementTree as ET

OUT = sys.argv[1]
HOLD = 20


def adb(*args):
    return subprocess.run(["adb", *args], check=True, capture_output=True, timeout=60).stdout


def nodes():
    for _ in range(5):
        dump = adb("exec-out", "uiautomator", "dump", "/dev/tty").decode("utf-8", "replace")
        match = re.search(r"<\?xml.*</hierarchy>", dump, re.S)
        if match:
            return list(ET.fromstring(match.group(0)).iter("node"))
        time.sleep(1)
    raise SystemExit("The screen could not be read.")


def slow_service():
    server = socket.create_server(("0.0.0.0", 5101))

    def hold(connection):
        time.sleep(HOLD)
        connection.close()

    while True:
        threading.Thread(target=hold, args=(server.accept()[0],), daemon=True).start()


def shot(name):
    """Keeps a picture, and writes what is on the screen and where to the job's log."""
    with open(f"{OUT}/{name}.png", "wb") as file:
        file.write(adb("exec-out", "screencap", "-p"))
    print(f"--- {name}")
    for node in nodes():
        words = node.get("text") or node.get("hint") or node.get("content-desc")
        if words:
            print(f"{node.get('bounds'):>24} {node.get('class', '').split('.')[-1]:<14} {'' if node.get('enabled') == 'true' else '(disabled) '}{words}", flush=True)


def find(text, seconds=20):
    """The node whose text or description starts with the words, waiting for it."""
    end = time.time() + seconds
    while True:
        seen = nodes()
        for node in seen:
            if node.get("text", "").startswith(text) or node.get("content-desc", "").startswith(text):
                return node
        if time.time() > end:
            shot("failed")
            raise SystemExit(f"Not on the screen: {text!r}. Seen: {[n.get('text') for n in seen if n.get('text')]}")
        time.sleep(1)


def tap(node):
    left, top, right, bottom = map(int, re.findall(r"\d+", node.get("bounds")))
    adb("shell", "input", "tap", str((left + right) // 2), str((top + bottom) // 2))
    time.sleep(1)


def button(text):
    return next((n for n in nodes() if n.get("text") == text and n.get("class") == "android.widget.Button"), None)


def inputs():
    return [n for n in nodes() if n.get("class") == "android.widget.EditText"]


def close_keyboard():
    if b"mInputShown=true" in adb("shell", "dumpsys", "input_method"):
        adb("shell", "input", "keyevent", "BACK")
        time.sleep(1)


def expect(condition, message):
    if not condition:
        shot("failed")
        raise SystemExit(message)


find("Please select your nationality")
expect(button("Login").get("enabled") == "false" and button("Create account").get("enabled") == "false", "Login or Create account can be pressed before a nationality is selected.")
shot("1-nationality")

tap(inputs()[0])
tap(find("Jamaica"))
expect(button("Login").get("enabled") == "true", "Login stays disabled after a nationality is selected.")
tap(button("Create account"))

find("Create your account")
expect(button("Sign in") is None, "The registration screen has a Sign in button.")
tap(find("Send me a code"))
find("Enter your name.")
shot("2-required-fields")

for index, value in enumerate(["Demo", "demo@example.test", "synthetic-password-1", "synthetic-password-1"]):
    tap(inputs()[index])
    adb("shell", "input", "text", value)
    if index == 0:
        shot("3-keyboard")
    close_keyboard()
expect(not any(n.get("text") == "Enter your name." for n in nodes()), "An error stays after its field was corrected.")
shot("4-filled")

threading.Thread(target=slow_service, daemon=True).start()
time.sleep(1)
tap(find("Send me a code"))
find("One moment, please", 8)
adb("shell", "input", "keyevent", "BACK")
time.sleep(1)
expect(any(n.get("text", "").startswith("One moment, please") for n in nodes()), "The Back key closes the waiting screen.")
shot("5-waiting")
find("No connection", 60)
shot("6-error-page")
tap(find("Back to the page"))
find("demo@example.test")
print("First screens passed.")
