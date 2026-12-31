"""How many crash and screenshot notes testers sent for each day, and Apple's own totals of hangs and crashes for each build.
Prints counts and names of functions only: no words, pictures, names, addresses or devices of testers."""
import collections, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import store_page

apple = store_page.Apple()
for kind in ("betaFeedbackCrashSubmissions", "betaFeedbackScreenshotSubmissions"):
    answer = apple.get(apple.path + "/" + kind, **{"fields__" + kind: "createdDate", "limit": 50, "sort": "-createdDate"})
    days = collections.Counter(item["attributes"]["createdDate"][:10] for item in answer.get("data") or [])
    print(kind, dict(days), answer.get("problem", ""))
builds = apple.get("/v1/builds", filter__app=apple.app["id"], sort="-uploadedDate", limit=4)
print(builds.get("problem", ""))
for build in builds.get("data") or []:
    signs = apple.get("/v1/builds/" + build["id"] + "/diagnosticSignatures", limit=15)
    print("build", build["attributes"]["version"], build["attributes"]["uploadedDate"][:16], signs.get("problem", ""))
    for sign in signs.get("data") or []:
        print("  ", sign["attributes"].get("diagnosticType"), sign["attributes"].get("weight"), sign["attributes"].get("signature"))
