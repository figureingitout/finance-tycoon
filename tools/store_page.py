"""Shows and fills the App Store page. Personal details are never printed, because logs here are public.

store_page.py show       what Apple has now
store_page.py name       takes the name in store/page.json, if nobody else has it
store_page.py fill       puts the text, the forms and the pictures from store/ on the page
store_page.py pictures   replaces only the pictures
store_page.py check      looks at the files in store/ without asking Apple
Nothing here sends the app to review. The contact for the review is filled in by hand at Apple.
"""
import hashlib, json, os, sys, urllib.error, urllib.parse, urllib.request

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import apple_keys

HOST = "https://api.appstoreconnect.apple.com"
FOLDER = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "store")
LIMITS = {"name": 30, "subtitle": 30, "keywords": 100, "promotional_text": 170}
# The folder in store/screenshots, and the size of its pictures.
SCREENS = {"APP_IPHONE_67": (1320, 2868), "APP_IPHONE_61": (1206, 2622)}


class Apple:
    def __init__(self):
        self.signed = apple_keys.token(apple_keys.private_key())
        self.app = self.get("/v1/apps", filter__bundleId=os.environ["BUNDLE_ID"])["data"][0]
        self.path = "/v1/apps/" + self.app["id"]

    def call(self, method, path, body=None):
        request = urllib.request.Request(HOST + path, method=method, data=None if body is None else json.dumps(body).encode(),
                                         headers={"Authorization": "Bearer " + self.signed, "Content-Type": "application/json"})
        try:
            with urllib.request.urlopen(request, timeout=60) as reply:
                return json.loads(reply.read() or b"{}")
        except urllib.error.HTTPError as error:
            details = json.loads(error.read() or b"{}").get("errors", [])
            return {"data": None, "problem": str(error.code) + " " + "; ".join(e.get("title", "") + " " + e.get("detail", "") for e in details)}

    def get(self, path, **query):
        return self.call("GET", path + ("?" + urllib.parse.urlencode({name.replace("__", "[") + "]" if "__" in name else name: text for name, text in query.items()}) if query else ""))

    def change(self, what, method, path, kind, id=None, attributes=None, relationships=None, included=None):
        data = {"type": kind}
        if id: data["id"] = id
        if attributes: data["attributes"] = attributes
        if relationships: data["relationships"] = relationships
        answer = self.call(method, path, {"data": data, **({"included": included} if included else {})})
        if "problem" in answer:
            apple_keys.fail(what + ": " + answer["problem"])
        print("done:", what)
        return answer["data"]

    def info(self):
        """The page that can still be changed."""
        return next(i for i in self.get(self.path + "/appInfos")["data"] if i["attributes"]["state"] not in ("READY_FOR_DISTRIBUTION", "REPLACED_WITH_NEW_INFO"))

    def version(self):
        return next(v for v in self.get(self.path + "/appStoreVersions")["data"] if v["attributes"]["appStoreState"] in ("PREPARE_FOR_SUBMISSION", "DEVELOPER_REJECTED", "REJECTED", "METADATA_REJECTED"))

    def english(self, path):
        return next(t for t in self.get(path)["data"] if t["attributes"]["locale"] == "en-US")


def show(apple):
    print("app", json.dumps(apple.app["attributes"], indent=1))
    for info in apple.get(apple.path + "/appInfos")["data"]:
        print("info", json.dumps(info["attributes"], indent=1))
        here = "/v1/appInfos/" + info["id"]
        for text in apple.get(here + "/appInfoLocalizations")["data"]:
            print("  text", json.dumps(text["attributes"]))
        print("  age", json.dumps(apple.get(here + "/ageRatingDeclaration")["data"], indent=1))
        for name in ("primaryCategory", "primarySubcategoryOne", "primarySubcategoryTwo", "secondaryCategory"):
            found = apple.get(here + "/" + name).get("data")
            print("  " + name, found and found["id"])
    for version in apple.get(apple.path + "/appStoreVersions")["data"]:
        print("version", json.dumps(version["attributes"], indent=1))
        here = "/v1/appStoreVersions/" + version["id"]
        for text in apple.get(here + "/appStoreVersionLocalizations")["data"]:
            print("  text", json.dumps(text["attributes"]))
            for pictures in apple.get("/v1/appStoreVersionLocalizations/" + text["id"] + "/appScreenshotSets")["data"]:
                found = apple.get("/v1/appScreenshotSets/" + pictures["id"] + "/appScreenshots")["data"]
                print("  pictures", pictures["attributes"]["screenshotDisplayType"], [(p["attributes"]["fileName"], p["attributes"]["assetDeliveryState"]["state"]) for p in found])
        review = apple.get(here + "/appStoreReviewDetail").get("data")
        print("  review details filled in:", sorted(k for k, v in (review or {"attributes": {}})["attributes"].items() if v))
    for name in ("appPriceSchedule", "appAvailabilityV2"):
        found = apple.get(apple.path + "/" + name)
        print(name, "yes" if found.get("data") else found.get("problem", "nothing"))


def read(name):
    with open(os.path.join(FOLDER, name), encoding="utf-8") as file:
        return file.read().strip()


def checked():
    """Everything in store/, if it keeps to Apple's limits."""
    page = json.loads(read("page.json"))
    page["description"], page["notes"] = read("description.txt"), read("review-notes.txt")
    for name, limit in {**LIMITS, "description": 4000}.items():
        if not 0 < len(page[name]) <= limit: apple_keys.fail(f"{name} has {len(page[name])} letters, and Apple takes up to {limit}.")
    if len(page["notes"].encode()) > 4000: apple_keys.fail("The notes for the review are too long.")
    page["pictures"] = {}
    for kind, size in SCREENS.items():
        folder = os.path.join(FOLDER, "screenshots", kind)
        # By the number at the start of the name, so that 10 comes last and not right after 1.
        files = sorted(os.listdir(folder), key=lambda name: (int(name.split("-")[0]), name)) if os.path.isdir(folder) else []
        if not 1 <= len(files) <= 10: apple_keys.fail(f"{kind} needs one to ten pictures, not {len(files)}.")
        page["pictures"][kind] = []
        for name in files:
            with open(os.path.join(folder, name), "rb") as file: data = file.read()
            # A PNG says its size and its kind of color right at the start. Kind 2 has no see-through parts.
            found = int.from_bytes(data[16:20], "big"), int.from_bytes(data[20:24], "big")
            if data[:8] != b"\x89PNG\r\n\x1a\n" or found != size or data[25] != 2: apple_keys.fail(f"{name} must be a PNG of {size} without see-through parts.")
            page["pictures"][kind].append((name, data))
    return page


def take_name(apple):
    page = json.loads(read("page.json"))
    text = apple.english("/v1/appInfos/" + apple.info()["id"] + "/appInfoLocalizations")
    apple.change("the name " + page["name"], "PATCH", "/v1/appInfoLocalizations/" + text["id"], "appInfoLocalizations", text["id"], {"name": page["name"]})


def one(kind, id):
    return {"data": {"type": kind, "id": id}}


def fill(apple, page):
    info, version = apple.info(), apple.version()
    text = apple.english("/v1/appInfos/" + info["id"] + "/appInfoLocalizations")
    apple.change("name, subtitle and privacy link", "PATCH", "/v1/appInfoLocalizations/" + text["id"], "appInfoLocalizations", text["id"],
                 {"name": page["name"], "subtitle": page["subtitle"], "privacyPolicyUrl": page["privacy_url"]})
    main, first, second = page["categories"]
    apple.change("categories", "PATCH", "/v1/appInfos/" + info["id"], "appInfos", info["id"],
                 relationships={"primaryCategory": one("appCategories", main), "primarySubcategoryOne": one("appCategories", first), "primarySubcategoryTwo": one("appCategories", second)})
    age = apple.get("/v1/appInfos/" + info["id"] + "/ageRatingDeclaration")["data"]
    apple.change("age answers", "PATCH", "/v1/ageRatingDeclarations/" + age["id"], "ageRatingDeclarations", age["id"], page["age"])
    apple.change("content rights", "PATCH", apple.path, "apps", apple.app["id"], {"contentRightsDeclaration": page["content_rights"]})
    apple.change("copyright, and release only by hand", "PATCH", "/v1/appStoreVersions/" + version["id"], "appStoreVersions", version["id"], {"copyright": page["copyright"], "releaseType": "MANUAL"})
    text = apple.english("/v1/appStoreVersions/" + version["id"] + "/appStoreVersionLocalizations")
    apple.change("description, keywords and support link", "PATCH", "/v1/appStoreVersionLocalizations/" + text["id"], "appStoreVersionLocalizations", text["id"],
                 {"description": page["description"], "keywords": page["keywords"], "promotionalText": page["promotional_text"], "supportUrl": page["support_url"]})

    review = apple.get("/v1/appStoreVersions/" + version["id"] + "/appStoreReviewDetail").get("data")
    notes = {"notes": page["notes"], "demoAccountRequired": False}
    if review and review["attributes"].get("notes") == page["notes"]: print("The notes for the review are there already.")
    elif review: apple.change("notes for the review", "PATCH", "/v1/appStoreReviewDetails/" + review["id"], "appStoreReviewDetails", review["id"], notes)
    else: apple.change("notes for the review", "POST", "/v1/appStoreReviewDetails", "appStoreReviewDetails", attributes=notes, relationships={"appStoreVersion": one("appStoreVersions", version["id"])})

    points = apple.get(apple.path + "/appPricePoints", filter__territory="USA", limit="200")["data"]
    free = next(p for p in points if float(p["attributes"]["customerPrice"]) == 0)
    apple.change("price: free", "POST", "/v1/appPriceSchedules", "appPriceSchedules",
                 relationships={"app": one("apps", apple.app["id"]), "baseTerritory": one("territories", "USA"), "manualPrices": {"data": [{"type": "appPrices", "id": "${free}"}]}},
                 included=[{"type": "appPrices", "id": "${free}", "attributes": {"startDate": None}, "relationships": {"appPricePoint": one("appPricePoints", free["id"])}}])

    if apple.get(apple.path + "/appAvailabilityV2").get("data"):
        print("The countries are set already. Change them at Apple.")
    else:
        # Apple wants to hear about every country, also the ones left out.
        every = [t["id"] for t in apple.get("/v1/territories", limit="200")["data"]]
        apple.change("countries: " + ", ".join(page["countries"]), "POST", "/v2/appAvailabilities", "appAvailabilities", attributes={"availableInNewTerritories": False},
                     relationships={"app": one("apps", apple.app["id"]), "territoryAvailabilities": {"data": [{"type": "territoryAvailabilities", "id": "${" + t + "}"} for t in every]}},
                     included=[{"type": "territoryAvailabilities", "id": "${" + t + "}", "attributes": {"available": t in page["countries"]}, "relationships": {"territory": one("territories", t)}} for t in every])

    put_pictures(apple, page)


def put_pictures(apple, page):
    text = apple.english("/v1/appStoreVersions/" + apple.version()["id"] + "/appStoreVersionLocalizations")
    sets = {s["attributes"]["screenshotDisplayType"]: s["id"] for s in apple.get("/v1/appStoreVersionLocalizations/" + text["id"] + "/appScreenshotSets")["data"]}
    for kind, pictures in page["pictures"].items():
        # Old pictures go first, so that the order is the order of the files.
        if kind in sets: apple.call("DELETE", "/v1/appScreenshotSets/" + sets[kind])
        made = apple.change("place for " + kind, "POST", "/v1/appScreenshotSets", "appScreenshotSets", attributes={"screenshotDisplayType": kind},
                            relationships={"appStoreVersionLocalization": one("appStoreVersionLocalizations", text["id"])})
        for name, data in pictures:
            shot = apple.change("room for " + name, "POST", "/v1/appScreenshots", "appScreenshots", attributes={"fileName": name, "fileSize": len(data)}, relationships={"appScreenshotSet": one("appScreenshotSets", made["id"])})
            for part in shot["attributes"]["uploadOperations"]:
                urllib.request.urlopen(urllib.request.Request(part["url"], method=part["method"], data=data[part["offset"]:part["offset"] + part["length"]],
                                                              headers={h["name"]: h["value"] for h in part["requestHeaders"]}), timeout=120).close()
            apple.change(name, "PATCH", "/v1/appScreenshots/" + shot["id"], "appScreenshots", shot["id"], {"uploaded": True, "sourceFileChecksum": hashlib.md5(data).hexdigest()})


if __name__ == "__main__":
    step = " ".join(sys.argv[1:])
    if step == "show": show(Apple())
    elif step == "name": take_name(Apple())
    elif step == "check": checked()
    elif step == "pictures":
        page = checked()
        put_pictures(Apple(), page)
    elif step == "fill":
        page = checked()
        fill(Apple(), page)
    else: sys.exit(__doc__)
