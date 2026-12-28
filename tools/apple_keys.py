"""Checks the four Apple secrets before a build uses them. Never prints a secret.

apple_keys.py check        looks at each value, then signs in to App Store Connect, finds the app
                           and checks that iCloud is turned on for it
apple_keys.py write PATH   saves the private key in the exact form Xcode needs
"""
import base64, binascii, json, os, re, subprocess, sys, tempfile, time, urllib.error, urllib.parse, urllib.request


def fail(message):
    print("::error::" + message)
    sys.exit(1)


def value(name):
    return os.environ.get(name, "").strip().lstrip("\ufeff").strip()


def private_key():
    """Accepts a pasted key with lost line breaks or lost first and last lines."""
    text = value("ASC_PRIVATE_KEY").replace("\\n", "\n")
    body = re.sub(r"\s", "", re.sub(r"-----[^-]*-----", "", text))
    try:
        der = base64.b64decode(body, validate=True)
    except (binascii.Error, ValueError):
        der = b""
    lines = [body[i:i + 64] for i in range(0, len(body), 64)]
    pem = "-----BEGIN PRIVATE KEY-----\n" + "\n".join(lines) + "\n-----END PRIVATE KEY-----\n"
    good = len(der) > 60 and subprocess.run(["openssl", "pkey", "-noout"], input=pem.encode(), capture_output=True).returncode == 0
    if good:
        return pem
    if re.fullmatch(r"[A-Z0-9]{10}", text):
        hint = "It looks like a Key ID or Team ID."
    elif re.fullmatch(r"[0-9a-fA-F-]{36}", text):
        hint = "It looks like the Issuer ID."
    elif "BEGIN PRIVATE KEY" in text:
        hint = "It starts like a key, but part of it is missing or changed."
    elif text.lower().endswith(".p8") or "\\" in text or "/" in text and len(text) < 100:
        hint = "It looks like a file name, not what is inside the file."
    else:
        hint = "It does not look like a key file."
    fail("ASC_PRIVATE_KEY is not a complete .p8 key. " + hint)


def write(path, text):
    with os.fdopen(os.open(path, os.O_WRONLY | os.O_CREAT | os.O_TRUNC, 0o600), "w") as file:
        file.write(text)


def encode(data):
    return base64.urlsafe_b64encode(data).rstrip(b"=")


def token(pem):
    now = int(time.time())
    header = {"alg": "ES256", "kid": value("ASC_KEY_ID"), "typ": "JWT"}
    claims = {"iss": value("ASC_ISSUER_ID"), "iat": now, "exp": now + 300, "aud": "appstoreconnect-v1"}
    message = b".".join(encode(json.dumps(part).encode()) for part in (header, claims))
    with tempfile.TemporaryDirectory() as folder:
        path = os.path.join(folder, "key.p8")
        write(path, pem)
        der = subprocess.run(["openssl", "dgst", "-sha256", "-sign", path], input=message, capture_output=True, check=True).stdout
    # OpenSSL wraps the two 32-byte numbers of the signature; the token needs them bare.
    first = der[4:4 + der[3]]
    second = der[6 + der[3]:]
    return (message + b"." + encode(b"".join(n.lstrip(b"\0").rjust(32, b"\0") for n in (first, second)))).decode()


def check():
    if not re.fullmatch(r"[A-Z0-9]{10}", value("ASC_KEY_ID")):
        fail("ASC_KEY_ID should be 10 capital letters and digits.")
    if not re.fullmatch(r"[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}", value("ASC_ISSUER_ID")):
        fail("ASC_ISSUER_ID should be 36 characters with four dashes.")
    if not re.fullmatch(r"[A-Z0-9]{10}", value("APPLE_TEAM_ID")):
        fail("APPLE_TEAM_ID should be 10 capital letters and digits.")
    pem = private_key()
    print("All four Apple values have the right shape.")
    bundle = os.environ["BUNDLE_ID"]
    signed = token(pem)
    apps = ask("apps", {"filter[bundleId]": bundle, "fields[apps]": "bundleId"}, signed)["data"]
    if not any(app["attributes"]["bundleId"] == bundle for app in apps):
        fail("The key works, but App Store Connect has no app with the bundle ID " + bundle + ".")
    print("Apple accepted the key, and the app exists in App Store Connect.")
    found = ask("bundleIds", {"filter[identifier]": bundle, "include": "bundleIdCapabilities", "limit[bundleIdCapabilities]": 50}, signed)
    ours = [item["id"] for item in found["data"] if item["attributes"]["identifier"] == bundle]
    if not ours:
        fail("Apple has no App ID " + bundle + ".")
    links = [link["id"] for item in found["data"] if item["id"] in ours
             for link in item["relationships"]["bundleIdCapabilities"].get("data", [])]
    turned_on = sorted(item["attributes"]["capabilityType"] for item in found.get("included", [])
                       if item["type"] == "bundleIdCapabilities" and item["id"] in links)
    print("Turned on for the App ID: " + (", ".join(turned_on) or "nothing"))
    if "ICLOUD" not in turned_on:
        fail("iCloud is not turned on for the App ID " + bundle + ".")


def ask(what, query, signed):
    url = "https://api.appstoreconnect.apple.com/v1/" + what + "?" + urllib.parse.urlencode(query)
    try:
        with urllib.request.urlopen(urllib.request.Request(url, headers={"Authorization": "Bearer " + signed}), timeout=30) as reply:
            return json.load(reply)
    except urllib.error.HTTPError as error:
        if error.code == 401:
            fail("Apple refused the key. ASC_KEY_ID, ASC_ISSUER_ID and ASC_PRIVATE_KEY do not belong together, or the key was revoked.")
        if error.code == 403:
            fail("Apple knows the key but it may not do this. It needs the Admin role, and any new agreement must be accepted.")
        fail("App Store Connect answered with error " + str(error.code) + ".")


if __name__ == "__main__":
    if len(sys.argv) == 3 and sys.argv[1] == "write":
        write(sys.argv[2], private_key())
    elif sys.argv[1:] == ["check"]:
        check()
    else:
        sys.exit(__doc__)
