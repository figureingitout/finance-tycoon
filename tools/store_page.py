"""Shows what the App Store page has now. Reads only. Personal details are never printed, because logs here are public.

store_page.py show
"""
import json, os, sys, urllib.error, urllib.parse, urllib.request

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import apple_keys

HOST = "https://api.appstoreconnect.apple.com"


def call(signed, path, **query):
    url = path if path.startswith("https://") else HOST + path
    if query:
        url += "?" + urllib.parse.urlencode({name.replace("__", "[") + "]" if "__" in name else name: text for name, text in query.items()})
    request = urllib.request.Request(url, headers={"Authorization": "Bearer " + signed})
    try:
        with urllib.request.urlopen(request, timeout=60) as reply:
            return json.load(reply)
    except urllib.error.HTTPError as error:
        details = json.loads(error.read() or b"{}").get("errors", [])
        return {"data": None, "problem": str(error.code) + " " + "; ".join(e.get("title", "") + " " + e.get("detail", "") for e in details)}


def show():
    signed = apple_keys.token(apple_keys.private_key())
    app = call(signed, "/v1/apps", filter__bundleId=os.environ["BUNDLE_ID"])["data"][0]
    path = "/v1/apps/" + app["id"]
    print("app", json.dumps(app["attributes"], indent=1))
    for info in call(signed, path + "/appInfos")["data"]:
        print("info", json.dumps(info["attributes"], indent=1))
        here = "/v1/appInfos/" + info["id"]
        for text in call(signed, here + "/appInfoLocalizations")["data"]:
            print("  text", json.dumps(text["attributes"]))
        print("  age", json.dumps(call(signed, here + "/ageRatingDeclaration")["data"], indent=1))
        for name in ("primaryCategory", "primarySubcategoryOne", "primarySubcategoryTwo", "secondaryCategory"):
            found = call(signed, here + "/" + name).get("data")
            print("  " + name, found and found["id"])
    for version in call(signed, path + "/appStoreVersions")["data"]:
        print("version", json.dumps(version["attributes"], indent=1))
        here = "/v1/appStoreVersions/" + version["id"]
        for text in call(signed, here + "/appStoreVersionLocalizations")["data"]:
            print("  text", json.dumps(text["attributes"]))
        review = call(signed, here + "/appStoreReviewDetail").get("data")
        print("  review details filled in:", sorted(k for k, v in (review or {"attributes": {}})["attributes"].items() if v))
    for name in ("appPriceSchedule", "appAvailabilityV2", "betaAppReviewDetail"):
        found = call(signed, path + "/" + name)
        print(name, "yes" if found.get("data") else found.get("problem", "nothing"))
    games = call(signed, "/v1/appCategories/GAMES/subcategories")["data"]
    print("game categories", [g["id"] for g in games])


if __name__ == "__main__":
    if sys.argv[1:] == ["show"]:
        show()
    else:
        sys.exit(__doc__)
