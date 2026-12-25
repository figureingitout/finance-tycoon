"""Throwaway: finds out what an App Store profile for the app contains. Deletes the profile it makes."""
import base64, json, os, plistlib, re, subprocess, sys, urllib.error, urllib.parse, urllib.request
sys.argv = ["apple_keys.py", "check"]
exec(open("tools/apple_keys.py").read())
signed = token(private_key())
def call(method, what, body=None):
    request = urllib.request.Request("https://api.appstoreconnect.apple.com/v1/" + what, method=method,
        data=json.dumps(body).encode() if body else None, headers={"Authorization": "Bearer " + signed, "Content-Type": "application/json"})
    try:
        with urllib.request.urlopen(request, timeout=30) as reply:
            text = reply.read(); return json.loads(text) if text else {}
    except urllib.error.HTTPError as error:
        for e in json.loads(error.read()).get("errors", []): print("refused:", method, what.split("?")[0], error.code, e.get("code"), e.get("detail"))
        return None
def show(content):
    data = base64.b64decode(content)
    p = plistlib.loads(data[data.index(b"<?xml"):data.index(b"</plist>") + 8])
    e = p["Entitlements"]
    print("   certificates in profile:", len(p["DeveloperCertificates"]))
    for k in sorted(e):
        if "icloud" in k or "ubiquity" in k: print("  ", k, "=", re.sub(re.escape(value("APPLE_TEAM_ID")), "TEAM", str(e[k])))
bundle = os.environ["BUNDLE_ID"]
b = [x for x in call("GET", "bundleIds?" + urllib.parse.urlencode({"filter[identifier]": bundle}))["data"] if x["attributes"]["identifier"] == bundle][0]
caps = call("GET", "bundleIds/" + b["id"] + "/bundleIdCapabilities")
for c in caps["data"]: print("capability", c["attributes"]["capabilityType"], json.dumps(c["attributes"].get("settings")))
certs = call("GET", "certificates?limit=200")["data"]
counts = {}
for c in certs: counts[c["attributes"]["certificateType"]] = counts.get(c["attributes"]["certificateType"], 0) + 1
print("certificates by type:", counts)
old = call("GET", "bundleIds/" + b["id"] + "/profiles?limit=50")
for p in (old or {}).get("data", []):
    print("existing profile", p["attributes"]["profileType"], p["attributes"]["profileState"]); show(p["attributes"]["profileContent"])
for kind in ("DISTRIBUTION_MANAGED", "DISTRIBUTION", "IOS_DISTRIBUTION"):
    mine = [c for c in certs if c["attributes"]["certificateType"] == kind]
    if not mine: continue
    print("trying a profile with", kind)
    made = call("POST", "profiles", {"data": {"type": "profiles", "attributes": {"name": "Tycoon probe " + kind, "profileType": "IOS_APP_STORE"},
        "relationships": {"bundleId": {"data": {"type": "bundleIds", "id": b["id"]}},
                          "certificates": {"data": [{"type": "certificates", "id": mine[0]["id"]}]}}}})
    if made:
        show(made["data"]["attributes"]["profileContent"])
        print("deleted:", call("DELETE", "profiles/" + made["data"]["id"]) is not None)
