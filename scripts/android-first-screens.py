#!/usr/bin/env python3
"""Walks the wallet app on a running emulator (called by android-emulator-smoke.sh, SRS AT-136 to AT-139 and AT-146).

No VNTI service runs there. A stand-in on the home service's port (5101, Jamaica) first keeps the request waiting and hangs
up: the waiting screen, then the error page. Then it answers with android-stand-in.json, the recorded answers of a test
service with synthetic data, for a traveller in the guided application and for one with a granted country.
Usage: android-first-screens.py <output-dir> <package>
"""
import json
import os
import re
import struct
import subprocess
import sys
import threading
import time
import zlib
import xml.etree.ElementTree as ET
from collections import Counter
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

OUT, PACKAGE = sys.argv[1:3]
HOLD = 20
with open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "android-stand-in.json"), encoding="utf-8") as recorded:
    ANSWERS = json.load(recorded)

# A test fee of Trinidad and Tobago is due. The provider's page posts and is answered with a redirect to the portal, which no
# phone on a cable can open: the app must take that address as the way back, once.
CHECKOUT = "http://10.0.2.2:5101/pay/chk_walk"
PORTAL = "http://10.0.2.2:5999/applications?paid=chk_walk"
ANSWERS["unpaid"] = json.loads(json.dumps(ANSWERS["granted"]))
PIN = "2580"
for line in [*ANSWERS["unpaid"]["/api/traveller/applications"],
             *(a for s in ANSWERS["unpaid"]["/api/traveller/submissions"] for a in s["applications"])]:
    if line["destination"] == "TT":
        line.update(status="PaymentRequired", checkoutUrl=CHECKOUT)
# ADR-087: a trip whose identity check passed waits for its entry right, whose fee is due.
SOON = time.strftime("%Y-%m-%d", time.gmtime(time.time() + 5 * 86400))
WAITING = {**json.loads(json.dumps(ANSWERS["granted"]["/api/traveller/trips"][0])), "status": "waitingEntryRight", "reasons": [], "checkedAt": None, "arrivalDate": SOON, "departureDate": SOON}
RIGHT = {"id": "01a2ac0b-a336-7843-bd3d-000000000087", "draftId": WAITING["draftId"], "destination": "JM", "typeCode": "tourist-30", "status": "payment-required", "number": "JM-EV-SYNTHETIC1",
         "checkoutUrl": CHECKOUT.replace("walk", "trip"), "evisaReference": None, "entriesAllowed": 1, "entriesUsed": 0, "stayDays": 30, "validUntil": None, "reason": None, "createdAt": WAITING["createdAt"]}
WAITING["entryRight"] = RIGHT
ANSWERS["unpaid"]["/api/traveller/trips"] = [WAITING]
for offer in ANSWERS["unpaid"]["/api/traveller/trips/options"]:
    if offer["draftId"] == WAITING["draftId"]:
        offer.update(entryRightReady=False, entryRights=[RIGHT],
                     entryTypes=[{"code": "tourist-30", "label": {"en": "Tourist, single entry, 30 days"}, "fee": 15500, "currency": "JMD", "entries": 1, "stayDays": 30, "validDays": None}])


def adb(*args):
    return subprocess.run(["adb", *args], check=True, capture_output=True, timeout=60).stdout


def nodes():
    for _ in range(5):
        dump = adb("exec-out", "uiautomator", "dump", "/dev/tty").decode("utf-8", "replace")
        match = re.search(r"<\?xml.*</hierarchy>", dump, re.S)
        if match:
            return list(ET.fromstring(match.group(0)).iter("node"))
        time.sleep(1)
    raise SystemExit(f"The screen could not be read: {dump.strip()}")


def portrait():
    """A plain picture in place of a photo: nobody's face."""
    rows = b"".join(b"\0" + bytes((90 + y, 140, 180)) * 72 for y in range(96))
    parts = [(b"IHDR", struct.pack(">IIBBBBB", 72, 96, 8, 2, 0, 0, 0)), (b"IDAT", zlib.compress(rows)), (b"IEND", b"")]
    return b"\x89PNG\r\n\x1a\n" + b"".join(struct.pack(">I", len(c)) + k + c + struct.pack(">I", zlib.crc32(k + c)) for k, c in parts)


class HomeService(BaseHTTPRequestHandler):
    """The stand-in: it hangs up until a traveller of the recorded answers is chosen."""

    traveller = None
    refusal = None

    def do_GET(self):
        if self.path.startswith("/pay/"):
            self.send_response(200)
            self.send_header("Content-Type", "text/html")
            self.end_headers()
            self.wfile.write(b"<!doctype html><meta name=viewport content='width=device-width'><form method=post>"
                             b"<button style='width:100%;height:200px;font-size:32px'>Pay now</button></form>")
            return
        if self.path.startswith("/api/traveller/profile/photos/"):
            content = portrait()
            self.send_response(200)
            self.send_header("Content-Type", "image/png")
            self.send_header("Content-Length", str(len(content)))
            self.end_headers()
            self.wfile.write(content)
            return
        known = {**ANSWERS["always"], **ANSWERS.get(self.traveller, {})}
        self.answer(200, known[self.path]) if self.path in known else self.answer(404, {"title": "not recorded"})

    def do_POST(self):
        self.rfile.read(int(self.headers.get("Content-Length", 0)))
        if self.path.startswith("/pay/"):
            self.send_response(302)
            self.send_header("Location", PORTAL)
            self.send_header("Content-Length", "0")
            self.end_headers()
            return
        if self.traveller is None:
            time.sleep(HOLD)
            self.close_connection = True
            return
        if self.refusal and self.path == "/auth/v1/login":
            self.answer(401, {"error": "refused", "code": self.refusal})
            return
        self.answer(200, {"accessToken": "synthetic", "refreshToken": "synthetic"})

    do_PUT = do_POST

    def answer(self, status, body):
        content = json.dumps(body).encode()
        self.send_response(status)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(content)))
        self.end_headers()
        self.wfile.write(content)

    def log_message(self, form, *args):
        print("service:", form % args, flush=True)


def shot(name):
    """Keeps a picture, and writes what is on the screen and where to the job's log."""
    with open(f"{OUT}/{name}.png", "wb") as file:
        file.write(adb("exec-out", "screencap", "-p"))
    print(f"--- {name}")
    for node in nodes():
        words = node.get("text") or node.get("hint") or node.get("content-desc")
        if words:
            print(f"{node.get('bounds'):>24} {node.get('class', '').split('.')[-1]:<14} {'' if node.get('enabled') == 'true' else '(disabled) '}{words}", flush=True)


def contrast(node):
    """The contrast (WCAG 2) between the background of a part of the screen, its most common colour, and what stands out most on it."""
    raw = adb("exec-out", "screencap")
    width, height = int.from_bytes(raw[:4], "little"), int.from_bytes(raw[4:8], "little")
    pixels = raw[-width * height * 4:]
    left, top, right, bottom = edges(node)
    seen = Counter(pixels[(y * width + x) * 4:(y * width + x) * 4 + 3] for y in range(top, bottom) for x in range(left, right))

    def light(colour):
        parts = [c / 255 for c in colour]
        parts = [c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4 for c in parts]
        return 0.2126 * parts[0] + 0.7152 * parts[1] + 0.0722 * parts[2]

    background = light(seen.most_common(1)[0][0])
    return max((max(light(c), background) + 0.05) / (min(light(c), background) + 0.05) for c in seen)


def flag_line(flag, off=4):
    """Whether one row of the screen has all the colours of a flag. A gradient may round a colour, so each may be off by a little;
    below a title bar the bar's shadow makes the line about a tenth darker."""
    raw = adb("exec-out", "screencap")
    width, height = int.from_bytes(raw[:4], "little"), int.from_bytes(raw[4:8], "little")
    pixels = raw[-width * height * 4:]
    wanted = [bytes.fromhex(colour[1:]) for colour in flag]
    rows = []
    for y in range(height):
        row = {pixels[i:i + 3] for i in range(y * width * 4, (y + 1) * width * 4, 4)}
        if all(any(max(abs(a - b) for a, b in zip(seen, colour)) <= off for seen in row) for colour in wanted):
            return True
        rows.append(row)
    # For the log: what is where the line belongs, and where the page below the phone's bar begins.
    for y in range(0, min(height, 120), 4):
        print(f"row {y}: {' '.join(sorted('#' + colour.hex() for colour in rows[y])[:12])}", flush=True)
    return False


def scroll(turn):
    """Moves the page, or an open list, by a quarter of the screen: five turns down, then five back up, and so on."""
    width, height = map(int, re.findall(r"(\d+)x(\d+)", adb("shell", "wm", "size").decode())[-1])
    start, end = (60, 35) if turn // 5 % 2 == 0 else (35, 60)
    adb("shell", "input", "swipe", *map(str, (width // 2, height * start // 100, width // 2, height * end // 100, 400)))
    time.sleep(1)


def find(text, seconds=20):
    """The node whose text or description starts with the words, waiting for it; after a third of the time it scrolls."""
    end = time.time() + seconds
    still = time.time() + seconds / 3
    turn = 0
    text = text.casefold()
    while True:
        seen = nodes()
        for node in seen:
            if node.get("text", "").casefold().startswith(text) or node.get("content-desc", "").casefold().startswith(text):
                return node
        if time.time() > end:
            shot("failed")
            raise SystemExit(f"Not on the screen: {text!r}. Seen: {[n.get('text') for n in seen if n.get('text')]}")
        if time.time() > still:
            scroll(turn)
            turn += 1
        time.sleep(1)


def below(text):
    """The node with these words further down a page longer than find() scrolls."""
    for _ in range(25):
        found = next((n for n in nodes() if n.get("text", "").casefold().startswith(text.casefold())), None)
        if found is not None:
            return found
        scroll(0)
    shot("failed")
    expect(False, f"Not further down the page: {text!r}.")


def tap(node):
    left, top, right, bottom = map(int, re.findall(r"\d+", node.get("bounds")))
    adb("shell", "input", "tap", str((left + right) // 2), str((top + bottom) // 2))
    time.sleep(1)


def button(text):
    return next((n for n in nodes() if n.get("text") == text and n.get("class") == "android.widget.Button"), None)


def on_screen(text):
    """Whether the words are on the screen: the menu shows the word of the open page only and names the others for screen readers (ADR-098)."""
    return any(text in (n.get("text"), n.get("content-desc")) for n in nodes())


def restart():
    adb("shell", "am", "force-stop", PACKAGE)
    adb("shell", "monkey", "-p", PACKAGE, "-c", "android.intent.category.LAUNCHER", "1")


def confirm_pin():
    """Answers Android's own question with the PIN of the phone."""
    time.sleep(4)
    adb("shell", "input", "text", PIN)
    adb("shell", "input", "keyevent", "ENTER")
    time.sleep(2)


def reach(text):
    """The button with these words, scrolled into view."""
    for turn in range(15):
        found = button(text)
        if found is not None:
            return found
        scroll(turn)
    expect(False, f"No button {text!r}.")


def inputs():
    return [n for n in nodes() if n.get("class") == "android.widget.EditText"]


def edges(node):
    return list(map(int, re.findall(r"\d+", node.get("bounds"))))


def field(label):
    """The input under a label. A screen shows only some of the fields, so their order says nothing."""
    for turn in range(15):
        seen = nodes()
        words = next((n for n in seen if n.get("text", "").rstrip("* ") == label and n.get("class") == "android.widget.TextView"), None)
        if words is not None:
            below = [n for n in seen if n.get("class") == "android.widget.EditText" and edges(n)[1] >= edges(words)[3] - 4]
            if below:
                return min(below, key=lambda n: edges(n)[1])
        scroll(turn)
    expect(False, f"No field {label!r}.")


def calendar(name):
    """Opens Android's calendar at the arrival, where every day of the next month can be chosen (days that cannot are pale on purpose),
    and closes it, with a picture. Checks that a day and the buttons can be read."""
    tap(find("My trips"))
    tap(reach("New trip"))
    tap(field("Arrival date"))
    expect(find("OK").get("enabled") == "true" and find("Cancel").get("enabled") == "true", "The calendar's buttons are switched off.")
    tap(find("Next month"))
    time.sleep(2)
    shot(name)
    for words in ("15", "OK", "Cancel"):
        node = find(words)
        expect(node.get("enabled") == "true", f"{words!r} in the calendar is switched off.")
        ratio = contrast(node)
        print(f"calendar {words}: contrast {ratio:.1f}", flush=True)
        expect(ratio >= 4.5, f"{words!r} in the calendar can hardly be read: contrast {ratio:.1f}.")
    tap(find("Cancel"))
    adb("shell", "input", "keyevent", "BACK")
    time.sleep(1)


def close_keyboard():
    if b"mInputShown=true" in adb("shell", "dumpsys", "input_method"):
        adb("shell", "input", "keyevent", "BACK")
        time.sleep(1)


def submit():
    """The form's own button: the title of the page can have the same words."""
    close_keyboard()
    for turn in range(10):
        found = button("Create account")
        if found is not None:
            return tap(found)
        scroll(turn)
    expect(False, "The form has no button.")


def expect(condition, message):
    if not condition:
        shot("failed")
        raise SystemExit(message)


find("Please select your nationality")
find("One verified profile")
expect(reach("Login").get("enabled") == "false" and reach("Create account").get("enabled") == "false", "Login or Create account can be pressed before a nationality is selected.")
shot("1-nationality")

find("Please select your nationality")
tap(inputs()[0])
tap(find("Jamaica", 45))
expect(reach("Login").get("enabled") == "true", "Login stays disabled after a nationality is selected.")

# ADR-080: the colours of the country just selected, and the research page, which needs no service.
FLAG = ("#007749", "#ffb81c", "#000000")
expect(flag_line(FLAG), "The line in the colours of Jamaica's flag is not on the screen.")
tap(find("Potential countries"))
find("Potential member countries", 40)
shot("1a-potential-countries")
tap(button("Countries"))
tap(find("Show details for", 40))
find("Conclusions", 40)
shot("1b-one-country")
adb("shell", "input", "keyevent", "BACK")
# The list is back where it was, so its title is above the screen.
find("Show details for", 40)
adb("shell", "input", "keyevent", "BACK")
find("Please select your nationality", 40)
tap(reach("Create account"))

find("Create your account")
find("Jamaica")
expect(button("Sign in") is None, "The registration screen has a Sign in button.")
submit()
find("Enter your email address.")
shot("2-required-fields")

for label, value in [("Name as written in passport", "Rana%sSynthetic"), ("Email", "demo@example.test"), ("Password", "Synthetic-1"), ("Confirm password", "Synthetic-1")]:
    tap(field(label))
    adb("shell", "input", "text", value)
    if label == "Email":
        shot("3-keyboard")
    close_keyboard()
expect(not any(n.get("text") == "Enter your email address." for n in nodes()), "An error stays after its field was corrected.")
shot("4-filled")
tap(find("Show password"))
expect(any(n.get("text") == "Synthetic-1" for n in nodes()), "The eye does not show the password.")
shot("4b-password-shown")
tap(find("Hide password"))
expect(not any(n.get("text") == "Synthetic-1" for n in nodes()), "The eye does not hide the password again.")

threading.Thread(target=ThreadingHTTPServer(("0.0.0.0", 5101), HomeService).serve_forever, daemon=True).start()
submit()
find("One moment, please", 8)
adb("shell", "input", "keyevent", "BACK")
time.sleep(1)
expect(any(n.get("text", "").startswith("One moment, please") for n in nodes()), "The Back key closes the waiting screen.")
shot("5-waiting")
find("No connection", 60)
shot("6-error-page")
tap(find("Back to the page"))
find("demo@example.test", 40)

# Signed in, before the first application: the five steps, and only the pages that work already.
# ADR-096: the e-mail typed at the registration is still there, and an unknown one is told so.
HomeService.traveller = "flow"
HomeService.refusal = "not-registered"
# The phone has a PIN from here on, so the app offers to open with it.
adb("shell", "svc", "power", "stayon", "true")
adb("shell", "locksettings", "set-pin", PIN)
adb("shell", "input", "keyevent", "BACK")
tap(find("Login"))
find("Welcome back")
find("demo@example.test")
tap(field("Password"))
adb("shell", "input", "text", "Synthetic-1")
close_keyboard()
shot("6a-sign-in")
tap(reach("Sign in"))
find("This e-mail is not registered in Jamaica", 40)
shot("6b-not-registered")
HomeService.refusal = None
tap(reach("Sign in"))
tap(find("Turn on", 40))
confirm_pin()
find("Choose the countries", 40)
expect(on_screen("Settings"), "The menu does not name its pages for screen readers.")
expect(not on_screen("My trips"), "Trips is in the menu before the first application.")
shot("7-guided-application")

# Paying: the provider's page opens in the app, and its way back closes it once (it ended the app, Ahmad 29 December 2026).
HomeService.traveller = "unpaid"
restart()
# ADR-096: the app is locked at its start, and Android asks by itself.
time.sleep(8)
adb("shell", "input", "keyevent", "BACK")
time.sleep(3)
# The first press may only close the keyboard of Android's question.
if any("Tap to cancel authentication" in (n.get("content-desc") or "") for n in nodes()):
    adb("shell", "input", "keyevent", "BACK")
find("Hello, ", 40)
shot("7-locked")
tap(reach("Unlock"))
confirm_pin()
find("Application of", 60)
shot("7a-applications-list")
tap(reach("Open application"))
below("The fee is not refundable")
shot("7a-fee-due")
tap(next(n for n in nodes() if n.get("class") == "android.widget.Button" and n.get("text", "").startswith("Pay")))
tap(find("Pay now", 60))
find("Confirming payment", 60)
time.sleep(5)
expect(adb("shell", f"pidof {PACKAGE} || true").strip(), "The app ended after the payment.")
shot("7b-paid")
adb("shell", "input", "keyevent", "BACK")
tap(find("My trips", 40))
find("Payment due", 40)
expect(button("Pay the entry right") is not None, "The trip that waits for its entry right has no Pay button.")
shot("7c-trip-waits")

# The same phone after a country granted: every page of the menu opens.
HomeService.traveller = "granted"
# Without its screen lock the phone can no longer open the sign-in, and the app asks for the password.
adb("shell", "locksettings", "clear", "--old", PIN)
restart()
find("A fingerprint, a face or the screen lock", 60)
shot("7d-password-again")
for label, value in [("Email", "demo@example.test"), ("Password", "Synthetic-1")]:
    tap(field(label))
    adb("shell", "input", "text", value)
    close_keyboard()
tap(reach("Sign in"))
find("Application of", 60)
expect(flag_line(FLAG, 24), "The signed-in app does not have the colours of Jamaica's flag.")
find("Travel Jamaica")
shot("8-applications")
expect(not any("Sign out" in (n.get("text", ""), n.get("content-desc", "")) for n in nodes()), "Sign out is on a page that is not the profile.")
tap(reach("Open application"))
# Each country is one closed line; pressing it shows its details.
below("Trinidad and Tobago")
# The title bar and the top card name the country too; its line is the last one.
line = [n for n in nodes() if n.get("text") == "Jamaica"][-1]
expect(not any(n.get("text", "").startswith("Authorisation JMA") for n in nodes()), "A country that waits for nothing is open.")
shot("8a-closed-lines")
tap(line)
find("Authorisation JMA", 40)
find("Signed credential", 40)
shot("8b-one-application")
# ADR-092: the answer to a question of a country, to read back.
tap([n for n in nodes() if n.get("text") == "Trinidad and Tobago"][-1] if any(n.get("text") == "Trinidad and Tobago" for n in nodes()) else below("Trinidad and Tobago"))
below("At the Synthetic Hotel")
shot("8c-answer")
adb("shell", "input", "keyevent", "BACK")
# ADR-096: countries are added from the application, not from a tab.
expect(not on_screen("Apply"), "The Apply tab is still there.")
find("You have applied to all member countries", 40)
# One more country joins: the button is there, and its page.
joined = json.loads(json.dumps(next(i for i in ANSWERS["always"]["/catalogue"] if i["destination"] == "TT")))
joined["destination"] = "BB"
ANSWERS["granted"]["/catalogue"] = [*ANSWERS["always"]["/catalogue"], joined]
tap(find("My trips"))
tap(find("Applications"))
tap(reach("Add a country"))
find("Add countries to your application", 40)
shot("9-add-a-country")
# ADR-098: the terms open from the consent, on their own page.
# The link is a word inside the sentence of the box, so its place depends on the width of the letters.
for share in (40, 34, 46, 28):
    left, top, right, bottom = edges(below("I agree to the terms"))
    adb("shell", "input", "tap", str(left + (right - left) * share // 100), str(top + (bottom - top) // 4))
    time.sleep(3)
    if on_screen("Synthetic terms"):
        break
find("Synthetic terms", 40)
shot("9a-terms")
adb("shell", "input", "keyevent", "BACK")
find("I agree to the terms", 40)
adb("shell", "input", "keyevent", "BACK")
for number, (tab, words) in enumerate([("My trips", "New trip"), ("Wallet", "Turn the card"), ("Account", "Your profile")], 10):
    tap(find(tab))
    find(words, 40)
    shot(f"{number}-{tab.lower().replace(' ', '-')}")
tap(find("My trips"))
tap(reach("Past"))
find("Cleared for this trip", 40)
shot("10b-past-trips")
calendar("10a-calendar")
tap(find("Wallet"))
tap(find("Turn the card", 40))
find("Approved countries", 40)
shot("11a-card-back")
tap(find("Turn the card"))
find("Add to Google Wallet", 40)
shot("12-google-wallet")
tap(find("Order printed card", 40))
find("Delivery address", 40)
shot("12a-order-card")
adb("shell", "input", "keyevent", "BACK")
tap(find("Account"))
find("Your profile", 40)
for _ in range(25):
    if button("Sign out") is not None:
        break
    scroll(0)
expect(button("Sign out") is not None, "No sign out at the end of the profile.")
tap(button("Sign out"))
find("Sign out?")
shot("12b-sign-out")
tap(find("Cancel"))
for page in ("Your data", "Member countries", "Settings"):
    tap(find(page))
    shot(f"13-{page.lower().replace(' ', '-')}")
tap(find("Light or dark"))
time.sleep(2)
shot("13a-dark")
calendar("13b-calendar-dark")
tap(find("Account"))
tap(find("Settings"))
tap(find("Light or dark"))
time.sleep(2)
tap(find("العربية"))
find("طلب بتاريخ", 40)
shot("14-arabic")
print("The walk passed.")
