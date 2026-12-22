(function () {
    "use strict";

    const THEME_KEY = "theme";
    const darkQuery = typeof window.matchMedia === "function"
        ? window.matchMedia("(prefers-color-scheme: dark)")
        : null;
    let themeInitialized = false;

    function readStoredTheme() {
        try {
            const value = window.localStorage.getItem(THEME_KEY);
            return value === "light" || value === "dark" ? value : null;
        } catch (error) {
            return null;
        }
    }

    function writeStoredTheme(theme) {
        try {
            window.localStorage.setItem(THEME_KEY, theme);
        } catch (error) {
            // localStorage 不可用（隐私模式等）时仅保留当前会话主题
        }
    }

    function systemTheme() {
        return darkQuery && darkQuery.matches ? "dark" : "light";
    }

    function applyTheme(theme) {
        document.documentElement.dataset.theme = theme;
        return theme;
    }

    function currentTheme() {
        const applied = document.documentElement.dataset.theme;
        if (applied === "light" || applied === "dark") {
            return applied;
        }
        return readStoredTheme() || systemTheme();
    }

    function initTheme() {
        const theme = applyTheme(readStoredTheme() || systemTheme());
        if (!themeInitialized) {
            themeInitialized = true;
            if (darkQuery) {
                const onSystemChange = (event) => {
                    if (!readStoredTheme()) {
                        applyTheme(event.matches ? "dark" : "light");
                    }
                };
                if (typeof darkQuery.addEventListener === "function") {
                    darkQuery.addEventListener("change", onSystemChange);
                } else if (typeof darkQuery.addListener === "function") {
                    darkQuery.addListener(onSystemChange);
                }
            }
        }
        return theme;
    }

    function toggleTheme() {
        const next = currentTheme() === "dark" ? "light" : "dark";
        writeStoredTheme(next);
        return applyTheme(next);
    }

    function legacyCopy(value) {
        const area = document.createElement("textarea");
        area.value = value;
        area.setAttribute("readonly", "");
        area.style.position = "fixed";
        area.style.top = "0";
        area.style.left = "-9999px";
        document.body.appendChild(area);
        area.select();
        let copied = false;
        try {
            copied = document.execCommand("copy");
        } catch (error) {
            copied = false;
        }
        area.remove();
        return copied;
    }

    async function copyText(text) {
        const value = text == null ? "" : String(text);
        if (navigator.clipboard && typeof navigator.clipboard.writeText === "function") {
            try {
                await navigator.clipboard.writeText(value);
                return true;
            } catch (error) {
                // 非安全上下文或权限被拒时回退到 execCommand
            }
        }
        return legacyCopy(value);
    }

    function getPref(key) {
        try {
            return window.localStorage.getItem(key);
        } catch (error) {
            return null;
        }
    }

    function setPref(key, value) {
        try {
            if (value == null) {
                window.localStorage.removeItem(key);
            } else {
                window.localStorage.setItem(key, String(value));
            }
            return true;
        } catch (error) {
            return false;
        }
    }

    function focusSelector(selector) {
        try {
            const element = document.querySelector(selector);
            if (!element || typeof element.focus !== "function") {
                return false;
            }
            element.focus();
            return true;
        } catch (error) {
            return false;
        }
    }

    window.jls = {
        copyText,
        getPref,
        setPref,
        initTheme,
        toggleTheme,
        focusSelector
    };
})();
