import test from "node:test";
import assert from "node:assert/strict";
import {
    addThemeButton,
    buildModalScenario,
    createDotNetRef,
    createKeyEvent,
    createMatchMedia,
    createStorage,
    loadInterop
} from "./support/fake-dom.mjs";

test("copyText uses clipboard API and converts null to empty string", async () => {
    const { jls, clipboardWrites } = loadInterop();

    assert.equal(await jls.copyText("hello"), true);
    assert.equal(await jls.copyText(null), true);
    assert.deepEqual(clipboardWrites, ["hello", ""]);
});

test("copyText falls back to execCommand when clipboard rejects", async () => {
    const { jls, navigator, document } = loadInterop();
    navigator.clipboard.writeText = async () => {
        throw new Error("denied");
    };
    document.execCommand = (command) => command === "copy";

    assert.equal(await jls.copyText("fallback"), true);
});

test("copyText returns false when clipboard and execCommand both fail", async () => {
    const { jls, navigator, document } = loadInterop();
    navigator.clipboard.writeText = async () => {
        throw new Error("denied");
    };
    document.execCommand = () => false;

    assert.equal(await jls.copyText("nope"), false);
});

test("getPref and setPref read, write and remove values", () => {
    const { jls, storage } = loadInterop();

    assert.equal(jls.setPref("licenseName", "BlueSky"), true);
    assert.equal(jls.getPref("licenseName"), "BlueSky");
    assert.equal(jls.setPref("licenseName", 42), true);
    assert.equal(jls.getPref("licenseName"), "42");
    assert.equal(jls.setPref("licenseName", null), true);
    assert.equal(jls.getPref("licenseName"), null);
});

test("getPref and setPref return safe fallbacks when localStorage throws", () => {
    const failing = {
        getItem() {
            throw new Error("blocked");
        },
        setItem() {
            throw new Error("blocked");
        },
        removeItem() {
            throw new Error("blocked");
        }
    };
    const { jls } = loadInterop({ storage: failing });

    assert.equal(jls.getPref("theme"), null);
    assert.equal(jls.setPref("theme", "dark"), false);
});

test("setPrefs writes all entries atomically and rolls back on failure", () => {
    const storage = createStorage({ licenseName: "Old", assigneeName: "OldDev" });
    const { jls } = loadInterop({ storage });

    assert.equal(jls.setPrefs({ licenseName: "New", assigneeName: "NewDev" }), true);
    assert.equal(storage.getItem("licenseName"), "New");
    assert.equal(storage.getItem("assigneeName"), "NewDev");

    const failingStorage = createStorage({ licenseName: "Old", assigneeName: "OldDev" }, ["assigneeName"]);
    const failingJls = loadInterop({ storage: failingStorage }).jls;

    assert.equal(failingJls.setPrefs({ licenseName: "New", assigneeName: "NewDev" }), false);
    assert.equal(failingStorage.getItem("licenseName"), "Old");
    assert.equal(failingStorage.getItem("assigneeName"), "OldDev");
});

test("initTheme applies stored theme over system preference and updates toggle label", () => {
    const storage = createStorage({ theme: "light" });
    const media = createMatchMedia(true);
    let button = null;
    const env = loadInterop({
        storage,
        media,
        setup: (document) => {
            button = addThemeButton(document);
        }
    });

    assert.equal(env.jls.initTheme(), "light");
    assert.equal(env.document.documentElement.dataset.theme, "light");
    assert.equal(button.getAttribute("aria-label"), "切换到深色主题");
    assert.equal(button.getAttribute("title"), "切换到深色主题");
});

test("initTheme follows system preference when no manual theme is stored", () => {
    const media = createMatchMedia(true);
    const env = loadInterop({ media, setup: (document) => addThemeButton(document) });

    assert.equal(env.jls.initTheme(), "dark");
    assert.equal(env.document.documentElement.dataset.theme, "dark");
    assert.equal(env.document.querySelector("[data-theme-toggle]").getAttribute("aria-label"), "切换到浅色主题");
});

test("initTheme sets data-theme before toggle exists and hydrates label once it appears", () => {
    const media = createMatchMedia(true);
    const env = loadInterop({ media });

    assert.equal(env.jls.initTheme(), "dark");
    assert.equal(env.document.documentElement.dataset.theme, "dark");

    addThemeButton(env.document);
    env.jls.initTheme();

    assert.equal(env.document.querySelector("[data-theme-toggle]").getAttribute("aria-label"), "切换到浅色主题");
});

test("system color scheme change updates data-theme and notifies theme listeners", () => {
    const media = createMatchMedia(false);
    const env = loadInterop({ media, setup: (document) => addThemeButton(document) });
    const dotNetRef = createDotNetRef();

    env.jls.initTheme(dotNetRef);
    media.setMatches(true);

    assert.equal(env.document.documentElement.dataset.theme, "dark");
    assert.deepEqual(dotNetRef.calls, [["OnThemeChangedAsync", "dark"]]);
    assert.equal(env.document.querySelector("[data-theme-toggle]").getAttribute("aria-label"), "切换到浅色主题");
});

test("system color scheme change is ignored when user selected a theme manually", () => {
    const storage = createStorage({ theme: "dark" });
    const media = createMatchMedia(true);
    const env = loadInterop({ storage, media, setup: (document) => addThemeButton(document) });
    const dotNetRef = createDotNetRef();

    env.jls.initTheme(dotNetRef);
    media.setMatches(false);

    assert.equal(env.document.documentElement.dataset.theme, "dark");
    assert.deepEqual(dotNetRef.calls, []);
});

test("initTheme registers system listener once and detachThemeListener stops notifications", () => {
    const media = createMatchMedia(false);
    const env = loadInterop({ media, setup: (document) => addThemeButton(document) });
    const dotNetRef = createDotNetRef();

    env.jls.initTheme(dotNetRef, "toggle-1");
    env.jls.initTheme(dotNetRef, "toggle-1");
    assert.equal(media.listenerCount(), 1);

    env.jls.detachThemeListener("toggle-1");
    media.setMatches(true);

    assert.equal(env.document.documentElement.dataset.theme, "dark");
    assert.deepEqual(dotNetRef.calls, []);
});

test("toggleTheme flips theme, persists it and notifies listeners", () => {
    const media = createMatchMedia(false);
    const env = loadInterop({ media, setup: (document) => addThemeButton(document) });
    const dotNetRef = createDotNetRef();
    env.jls.initTheme(dotNetRef);

    assert.equal(env.jls.toggleTheme(), "dark");
    assert.equal(env.storage.getItem("theme"), "dark");
    assert.deepEqual(dotNetRef.calls, [["OnThemeChangedAsync", "dark"]]);
    assert.equal(env.jls.toggleTheme(), "light");
    assert.equal(env.storage.getItem("theme"), "light");
});

test("focusSelector focuses matching element and returns false for invalid selectors", () => {
    let target = null;
    const env = loadInterop({
        setup: (document) => {
            target = document.createElement("input");
            target.className = "search-bar-input";
            const wrapper = document.createElement("div");
            wrapper.className = "products";
            wrapper.appendChild(target);
            document.body.appendChild(wrapper);
        }
    });

    assert.equal(env.jls.focusSelector(".products .search-bar-input"), true);
    assert.equal(env.document.activeElement, target);
    assert.equal(env.jls.focusSelector(".missing"), false);
    assert.equal(env.jls.focusSelector("[invalid"), false);
});

test("openModal marks background inert and closeModal restores it", () => {
    let scenario = null;
    const env = loadInterop({ setup: (document) => {
        scenario = buildModalScenario(document);
    } });

    assert.equal(env.jls.openModal("modal-1", createDotNetRef()), true);
    assert.equal(scenario.page.hasAttribute("inert"), true);
    assert.equal(scenario.header.hasAttribute("inert"), true);
    assert.equal(scenario.main.hasAttribute("inert"), false);
    assert.equal(scenario.layer.hasAttribute("inert"), false);
    assert.equal(scenario.backdrop.hasAttribute("inert"), false);
    assert.equal(scenario.dialog.hasAttribute("inert"), false);

    assert.equal(env.jls.closeModal("modal-1"), true);
    assert.equal(scenario.page.hasAttribute("inert"), false);
    assert.equal(scenario.header.hasAttribute("inert"), false);
});

test("openModal preserves pre-existing inert attribute on close", () => {
    let scenario = null;
    const env = loadInterop({ setup: (document) => {
        scenario = buildModalScenario(document, { existingInert: true });
    } });

    env.jls.openModal("modal-1", createDotNetRef());
    env.jls.closeModal("modal-1");

    assert.equal(scenario.page.hasAttribute("inert"), true);
    assert.equal(scenario.header.hasAttribute("inert"), false);
});

test("openModal returns false for unknown dialog and closeModal for unknown entry", () => {
    const env = loadInterop();

    assert.equal(env.jls.openModal("missing", createDotNetRef()), false);
    assert.equal(env.jls.closeModal("missing"), false);
});

test("modal keeps focus trapped on Tab and Shift+Tab", () => {
    let scenario = null;
    const env = loadInterop({ setup: (document) => {
        scenario = buildModalScenario(document);
    } });
    env.jls.openModal("modal-1", createDotNetRef());
    assert.equal(env.document.listenerCount("keydown"), 1);

    env.document.activeElement = scenario.textInput;
    const forward = createKeyEvent("Tab");
    env.document.fire("keydown", forward);
    assert.equal(forward.prevented, true);
    assert.equal(env.document.activeElement, scenario.closeButton);

    const backward = createKeyEvent("Tab", { shiftKey: true });
    env.document.fire("keydown", backward);
    assert.equal(backward.prevented, true);
    assert.equal(env.document.activeElement, scenario.textInput);
});

test("Tab from dialog container moves focus to first focusable element", () => {
    let scenario = null;
    const env = loadInterop({ setup: (document) => {
        scenario = buildModalScenario(document);
    } });
    env.jls.openModal("modal-1", createDotNetRef());
    env.document.activeElement = scenario.dialog;

    const event = createKeyEvent("Tab");
    env.document.fire("keydown", event);

    assert.equal(event.prevented, true);
    assert.equal(env.document.activeElement, scenario.closeButton);
});

test("Escape invokes close callback and IME composition suppresses it", () => {
    let scenario = null;
    const env = loadInterop({ setup: (document) => {
        scenario = buildModalScenario(document);
    } });
    const dotNetRef = createDotNetRef();
    env.jls.openModal("modal-1", dotNetRef);

    const composing = createKeyEvent("Escape", { isComposing: true });
    env.document.fire("keydown", composing);
    assert.equal(composing.stopped, true);
    assert.deepEqual(dotNetRef.calls, []);

    const escape = createKeyEvent("Escape");
    env.document.fire("keydown", escape);
    assert.equal(escape.prevented, true);
    assert.equal(escape.stopped, true);
    assert.deepEqual(dotNetRef.calls, [["RequestCloseFromJsAsync"]]);
    assert.equal(env.document.listenerCount("keydown"), 1);
});

test("closeModal removes listener on last modal and returns focus to opener", () => {
    let scenario = null;
    let opener = null;
    const env = loadInterop({ setup: (document) => {
        scenario = buildModalScenario(document);
        opener = document.createElement("button");
        scenario.header.appendChild(opener);
    } });
    opener.focus();

    env.jls.openModal("modal-1", createDotNetRef());
    env.jls.closeModal("modal-1");

    assert.equal(env.document.listenerCount("keydown"), 0);
    assert.equal(env.document.activeElement, opener);
});
