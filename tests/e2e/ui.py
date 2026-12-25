#!/usr/bin/env python3
"""Browser test and screenshots against the server left running by `run.py --keep`.

    python3 tests/e2e/ui.py --url http://127.0.0.1:PORT --password PASSWORD --out shots [--part story]

The parts use different users and may run at the same time.
"""
import argparse
import os

from playwright.sync_api import sync_playwright


class Browser:
    def __init__(self, browser, args):
        self.browser, self.args, self.errors = browser, args, []

    def open_as(self, user, width=1280, height=760, button=True, **context):
        page = self.browser.new_context(viewport={"width": width, "height": height}, locale="en-US", device_scale_factor=self.args.scale, **context).new_page()
        page.on("pageerror", lambda e: self.errors.append("page error: " + str(e)))
        page.on("console", lambda m: self.errors.append(m.text) if m.type == "error" and "Wrapped" in m.text else None)
        page.goto(self.args.url + "/web/index.html")
        manual = page.locator("button.btnManual")
        page.locator("#txtManualName, button.btnManual").first.wait_for(state="attached", timeout=30000)
        page.wait_for_timeout(1000)
        if manual.is_visible():
            manual.click()
        page.fill("#txtManualName", user)
        page.fill("#txtManualPassword", self.args.password)
        page.keyboard.press("Enter")
        page.locator(".jw-open" if button else ".headerUserButton").first.wait_for(state="visible" if button else "attached", timeout=30000)
        page.wait_for_timeout(800)
        return page

    def shot(self, page, name, wait=1300):
        page.wait_for_timeout(wait)
        page.screenshot(path=os.path.join(self.args.out, name + ".png"))

    def check(self, what, condition, detail=""):
        print(("  ok   " if condition else "  FAIL ") + what + ("" if condition else "  " + str(detail)), flush=True)
        if not condition:
            self.errors.append(what)

    def walk(self, page, prefix):
        """Looks at every slide once."""
        seen, cut = [], []
        while True:
            node = page.locator(".jw-slide:not(.jw-leave)")
            seen.append(node.get_attribute("data-id"))
            self.shot(page, "%s-%02d-%s" % (prefix, len(seen), seen[-1]), 1500)
            wide = node.evaluate("n => n.scrollWidth - n.clientWidth")
            tall = node.evaluate("n => n.scrollHeight - n.clientHeight")
            if wide > 1 or tall > 1:
                cut.append((seen[-1], wide, tall))
            if page.locator(".jw-next").is_disabled():
                return seen, cut
            page.keyboard.press("ArrowRight")
            page.wait_for_timeout(450)


def slide(page):
    return page.locator(".jw-slide:not(.jw-leave)").get_attribute("data-id")


def story(b):
    page = b.open_as("carol")
    page.locator(".jw-note").wait_for(timeout=20000)
    b.check("a new review is announced", True)
    b.shot(page, "announcement")
    page.locator(".jw-note .jw-btn--main").click()
    page.locator('.jw-slide[data-id="intro"]').wait_for(timeout=20000)
    page.keyboard.press("Space")
    b.check("the space bar pauses", page.locator(".jw-player.jw-paused").count() == 1)
    seen, cut = b.walk(page, "story")
    b.check("the review tells a whole story", len(seen) >= 16 and seen[0] == "intro" and seen[-1] == "summary", seen)
    b.check("every slide fits the screen", not cut, cut)
    page.locator(".jw-slide .jw-btn", has_text="Share as picture").click()
    page.locator(".jw-share canvas").wait_for(timeout=15000)
    for name in ("Story", "Square", "Wide"):
        page.locator(".jw-share .jw-chip", has_text=name).click()
        page.wait_for_timeout(900)
        with page.expect_download() as download:
            page.locator(".jw-share .jw-btn--main").click()
        download.value.save_as(os.path.join(b.args.out, "picture-%s.png" % name.lower()))
    b.check("pictures can be downloaded", all(os.path.getsize(os.path.join(b.args.out, "picture-%s.png" % n)) > 50000 for n in ("story", "square", "wide")))
    b.shot(page, "share")
    page.keyboard.press("Escape")
    b.check("escape closes only the dialog", page.locator(".jw-share").count() == 0 and page.locator(".jw-player").count() == 1)
    page.keyboard.press("Escape")
    page.wait_for_timeout(500)
    b.check("and then the player", page.locator(".jw-player").count() == 0)
    page.reload()
    page.locator(".jw-open").wait_for(timeout=30000)
    page.wait_for_timeout(2500)
    b.check("the announcement does not come back", page.locator(".jw-note").count() == 0)
    b.shot(page, "home")


def periods(b):
    page = b.open_as("alice")
    page.goto(b.args.url + "/web/index.html?wrapped=all")
    page.locator(".jw-slide").wait_for(timeout=30000)
    b.check("a link opens a period directly", page.locator(".jw-select").input_value() == "me|all")
    page.keyboard.press("Space")
    b.walk(page, "all")
    page.locator(".jw-select").select_option(index=page.locator(".jw-select option").count() - 1)
    page.wait_for_timeout(2500)
    b.walk(page, "server")


def yours(b):
    page = b.open_as("alice")
    page.locator(".jw-open").click()
    page.locator('.jw-slide[data-id="intro"]').wait_for(timeout=20000)
    page.wait_for_timeout(500)
    before = slide(page)
    page.evaluate("document.querySelector('.jw-progress').style.setProperty('--seconds', '1.5s')")
    page.wait_for_timeout(2600)
    b.check("slides move on by themselves", before == "intro" and slide(page) != "intro", slide(page))
    page.keyboard.press("Space")
    while slide(page) != "quiz":
        page.keyboard.press("ArrowRight")
        page.wait_for_timeout(500)
    page.locator(".jw-option").first.click()
    b.check("the quiz answers", page.locator(".jw-option.jw-right").count() == 1 and page.locator(".jw-quiz + .jw-lead").inner_text() != "")
    b.shot(page, "quiz-answer")
    page.keyboard.press("ArrowRight")
    page.wait_for_timeout(600)
    ranking = slide(page)

    page.locator(".jw-top button[aria-label='Make it yours']").click()
    page.locator(".jw-panel").wait_for()
    themes = page.locator(".jw-theme").count()
    for index in range(themes):
        page.locator(".jw-theme").nth(index).click()
        name = page.locator(".jw-player").get_attribute("data-theme")
        b.shot(page, "theme-%02d-%s" % (index, name), 500)
    b.check("all themes can be chosen", themes == 15 and slide(page) == ranking, themes)
    page.locator(".jw-colors input").first.evaluate("n => { n.value = '#00ff88'; n.dispatchEvent(new Event('input')); }")
    b.check("own colors work", page.locator(".jw-player").evaluate("n => n.style.getPropertyValue('--a')") == "#00ff88")
    page.locator(".jw-theme", has_text="Neon").click()
    for effect in ("Posters", "Stars", "Bubbles", "Rays", "Grid", "Plain", "Glow"):
        page.locator(".jw-chip", has_text=effect).first.click()
        b.shot(page, "effect-" + effect.lower(), 500)
    for font in ("Rounded", "Serif", "Condensed", "Typewriter"):
        page.locator(".jw-chip", has_text=font).click()
        b.shot(page, "font-" + font.lower(), 300)
    for style in ("Wall", "List"):
        page.locator(".jw-chip", has_text=style).click()
        page.locator(".jw-chip", has_text="10").click()
        b.shot(page, "ranking-" + style.lower(), 500)
    page.locator(".jw-tab", has_text="Slides").click()
    b.shot(page, "panel-slides", 400)
    page.locator(".jw-sort-row", has_text="quiz").or_(page.locator(".jw-sort-row", has_text="Quiz")).first.locator("input").click()
    page.locator(".jw-tab", has_text="Privacy").click()
    title = page.locator(".jw-group").first.locator(".jw-toggle span").first.inner_text()
    page.locator(".jw-group").first.locator(".jw-toggle input").first.click()
    page.locator(".jw-group").first.locator(".jw-toggle small").wait_for(timeout=8000)
    page.wait_for_timeout(1000)
    b.shot(page, "panel-privacy", 1200)
    b.check("a hidden title disappears", title not in page.locator(".jw-stage").inner_text() and page.locator(".jw-group").first.locator(".jw-toggle", has_text=title).count() == 1, title)
    page.locator(".jw-group").first.locator(".jw-toggle input").first.click()
    page.wait_for_timeout(1200)
    page.locator(".jw-tab", has_text="AI").click()
    b.shot(page, "panel-ai", 500)
    page.locator(".jw-panel textarea").first.fill("Like a fairy tale")
    page.locator(".jw-btn", has_text="Create my version").click()
    page.locator(".jw-status", has_text="Done").wait_for(timeout=20000)
    b.check("the AI theme is used", page.locator(".jw-player").get_attribute("data-theme") == "ai" and page.locator(".jw-player").evaluate("n => n.style.getPropertyValue('--bg')") == "#1b1030")
    b.shot(page, "panel-ai-done", 900)
    page.locator(".jw-panel button[aria-label='Close settings']").click()
    seen, cut = b.walk(page, "ai")
    b.check("the slides of the AI are part of the story", seen.count("ai") == 2 and "quiz" not in seen, seen)
    b.check("its text is only text", page.locator(".jw-stage img[src='x']").count() == 0)
    b.check("ten places fit or scroll", all(c[1] <= 1 for c in cut), cut)
    for _ in range(30):
        page.keyboard.press("Tab")
    b.check("the keyboard stays inside", page.evaluate("document.querySelector('.jw-player').contains(document.activeElement)"))
    page.reload()
    page.locator(".jw-open").wait_for(timeout=30000)
    page.wait_for_timeout(800)
    page.locator(".jw-open").click()
    page.locator(".jw-slide").wait_for(timeout=20000)
    b.check("everything is kept after a reload", page.locator(".jw-player").get_attribute("data-font") == "serif" and page.locator(".jw-player").evaluate("n => n.style.getPropertyValue('--bg')") == "#1b1030")


def phone(b):
    page = b.open_as("admin", 390, 780, has_touch=True, is_mobile=True)
    if page.locator(".jw-note").count():
        b.shot(page, "phone-announcement", 300)
        page.locator(".jw-note .jw-btn").last.click()
    page.locator(".jw-open").click()
    page.locator('.jw-slide[data-id="intro"]').wait_for(timeout=20000)
    page.wait_for_timeout(500)
    page.touchscreen.tap(360, 640)
    page.wait_for_timeout(600)
    b.check("a tap on the right moves on", slide(page) == "total", slide(page))
    page.touchscreen.tap(20, 640)
    page.wait_for_timeout(600)
    b.check("a tap on the left goes back", slide(page) == "intro", slide(page))
    page.keyboard.press("Space")
    seen, cut = b.walk(page, "phone")
    b.check("nothing is wider than the phone", all(c[1] <= 1 for c in cut), cut)
    print("       scrolls:", [c for c in cut if c[2] > 1])
    page.locator(".jw-slide .jw-btn", has_text="Share as picture").click()
    page.locator(".jw-share canvas").wait_for(timeout=15000)
    b.shot(page, "phone-share")
    page.locator(".jw-share .jw-btn", has_text="Close").click()
    page.locator(".jw-top button[aria-label='Make it yours']").click()
    b.shot(page, "phone-panel")

    b.check("the close button is on the screen", page.locator(".jw-top button[aria-label='Close']").bounding_box()["x"] < 350)


def special(b):
    empty = b.open_as("bob", button=False)
    empty.wait_for_timeout(1500)
    b.check("without plays there is no button", empty.locator(".jw-open").count() == 0)
    empty.goto(b.args.url + "/web/index.html?wrapped")
    empty.locator(".jw-player").wait_for(timeout=30000)
    b.shot(empty, "empty")
    b.check("without plays there is a friendly text", "Nothing to look back on yet" in empty.locator(".jw-player").inner_text())
    # A page that was left open for a day, while the answer of the server changes.
    late = b.open_as("bob", button=False)
    late.wait_for_function("performance.getEntriesByType('resource').some(r => r.name.includes('JellyfinWrapped/Me?') && r.responseEnd)")
    answer = dict(late.evaluate("fetch('../JellyfinWrapped/Me', { headers: { Authorization: 'MediaBrowser Token=\"' + ApiClient.accessToken() + '\"' } }).then(r => r.json())"))
    late.route("**/JellyfinWrapped/Me?*", lambda route: route.fulfill(json=dict(answer, periods=[{"key": "2031", "kind": "year", "label": "2031"}], period="2031", announce="2031")))
    late.wait_for_timeout(4000)
    b.check("an open page does not ask all the time", late.locator(".jw-note").count() == 0)
    late.evaluate("() => { const now = Date.now, day = 86400000; const Old = Date; window.Date = class extends Old { constructor(...a) { a.length ? super(...a) : super(now() + day); } static now() { return now() + day; } }; }")
    late.locator(".jw-note", has_text="2031").wait_for(timeout=15000)
    b.check("but it notices the next day that a new year has opened", late.locator(".jw-open").count() == 1)
    late.unroute("**/JellyfinWrapped/Me?*")
    calm = b.open_as("carol", reduced_motion="reduce")
    if calm.locator(".jw-note").count():
        calm.locator(".jw-note .jw-btn").last.click()
    calm.locator(".jw-open").click()
    calm.locator('.jw-slide[data-id="intro"]').wait_for(timeout=20000)
    calm.wait_for_timeout(1500)
    b.check("without motion nothing moves on by itself", slide(calm) == "intro")


def settings(b):
    page = b.open_as("admin", 1280, 900)
    if page.locator(".jw-note").count():
        page.locator(".jw-note .jw-btn").last.click()
    page.goto(b.args.url + "/web/index.html#/configurationpage?name=JellyfinWrapped")
    page.locator("#JellyfinWrappedPage .jwcSlide").first.wait_for(timeout=30000)
    page.wait_for_timeout(1200)
    b.check("the settings page loads its values", page.locator("#Theme").input_value() == "aurora" and page.locator("#Title").input_value() == "Wrapped" and page.locator(".jwcStat").count() == 5)
    b.shot(page, "settings")
    for number, name in enumerate(("Slides", "When and for whom", "AI", "Data")):
        page.locator(".jwcSection h2", has_text=name).first.scroll_into_view_if_needed()
        page.evaluate("n => document.querySelectorAll('.jwcSection')[n].scrollIntoView()", number + 1)
        b.shot(page, "settings-%d" % (number + 1), 400)
    page.select_option("#Theme", "sunset")
    page.select_option("#Effect", "bubbles")
    page.locator("#jwcPreview").click()
    page.locator('.jw-player[data-theme="sunset"]').wait_for(timeout=8000)
    page.keyboard.press("Space")
    seen, cut = b.walk(page, "preview")
    b.check("the preview shows all slides", len(seen) >= 15 and not cut, (seen, cut))
    page.keyboard.press("Escape")
    page.wait_for_timeout(500)
    page.locator("#jwcModelsLoad").click()
    page.locator("#jwcAiResult", has_text="2 models found").wait_for(timeout=10000)
    page.locator("#jwcAiTest").click()
    page.wait_for_timeout(1500)
    b.check("the AI can be tested", "Here you go" in page.locator("#jwcAiResult").inner_text(), page.locator("#jwcAiResult").inner_text())
    page.locator("#jwcImport").click()
    page.locator("#jwcImportResult", has_text="Nothing new").wait_for(timeout=15000)
    page.locator(".jwcSlide input").nth(1).evaluate("n => n.click()")
    page.locator(".jwcSlide .jwcMove").nth(1).click()
    page.locator("#JellyfinWrappedPage button[type=submit]").click()
    page.wait_for_timeout(2000)
    page.goto(b.args.url + "/web/index.html#/dashboard")
    page.wait_for_timeout(1500)
    page.goto(b.args.url + "/web/index.html#/configurationpage?name=JellyfinWrapped")
    page.locator("#JellyfinWrappedPage .jwcSlide").first.wait_for(timeout=30000)
    page.wait_for_timeout(1500)
    b.check("settings are saved", page.locator("#Theme").input_value() == "sunset" and page.locator("#Effect").input_value() == "bubbles"
            and page.locator(".jwcSlide .jwcMove").count() == 2 * (page.locator(".jwcSlide").count() - 1))
    page.set_viewport_size({"width": 390, "height": 780})
    b.shot(page, "settings-phone")


PARTS = {"story": story, "yours": yours, "phone": phone, "periods": periods, "special": special, "settings": settings}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--url", required=True)
    parser.add_argument("--password", required=True)
    parser.add_argument("--out", required=True)
    parser.add_argument("--part", choices=sorted(PARTS))
    parser.add_argument("--scale", type=float, default=1)
    args = parser.parse_args()
    os.makedirs(args.out, exist_ok=True)
    with sync_playwright() as p:
        b = Browser(p.chromium.launch(), args)
        # Last, because it changes the defaults of the server.
        for name in [args.part] if args.part else ["story", "yours", "phone", "periods", "special", "settings"]:
            print(name)
            PARTS[name](b)
    for error in b.errors:
        print("ERROR", error)
    raise SystemExit(1 if b.errors else 0)


if __name__ == "__main__":
    main()
