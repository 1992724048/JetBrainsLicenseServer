(function () {
    "use strict";

    const THEME_KEY = "theme";
    const darkQuery = typeof window.matchMedia === "function"
        ? window.matchMedia("(prefers-color-scheme: dark)")
        : null;
    let themeInitialized = false;
    const themeListeners = new Map();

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

    function updateThemeToggle(theme) {
        const button = document.querySelector("[data-theme-toggle]");
        if (!button) {
            return;
        }
        const label = theme === "dark" ? "切换到浅色主题" : "切换到深色主题";
        button.setAttribute("aria-label", label);
        button.setAttribute("title", label);
    }

    function notifyThemeListeners(theme) {
        for (const [key, listener] of Array.from(themeListeners.entries())) {
            try {
                const pending = typeof listener.invokeMethodAsync === "function"
                    ? listener.invokeMethodAsync("OnThemeChangedAsync", theme)
                    : null;
                if (pending && typeof pending.catch === "function") {
                    pending.catch(() => {
                        themeListeners.delete(key);
                    });
                }
            } catch (error) {
                themeListeners.delete(key);
            }
        }
    }

    function applyTheme(theme) {
        const previous = document.documentElement.dataset.theme;
        document.documentElement.dataset.theme = theme;
        updateThemeToggle(theme);
        if (previous !== theme) {
            notifyThemeListeners(theme);
        }
        return theme;
    }

    function currentTheme() {
        const applied = document.documentElement.dataset.theme;
        if (applied === "light" || applied === "dark") {
            return applied;
        }
        return readStoredTheme() || systemTheme();
    }

    function initTheme(dotNetRef, listenerId) {
        const theme = applyTheme(readStoredTheme() || systemTheme());
        if (dotNetRef && typeof dotNetRef.invokeMethodAsync === "function") {
            themeListeners.set(listenerId || dotNetRef, dotNetRef);
        }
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

    function detachThemeListener(listenerId) {
        if (listenerId) {
            themeListeners.delete(listenerId);
        }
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

    function setPrefs(values) {
        if (!values || typeof values !== "object") {
            return false;
        }

        const entries = Array.isArray(values) ? values : Object.entries(values);
        const previous = [];
        try {
            for (const [key, rawValue] of entries) {
                previous.push([key, window.localStorage.getItem(key)]);
                if (rawValue == null) {
                    window.localStorage.removeItem(key);
                } else {
                    window.localStorage.setItem(key, String(rawValue));
                }
            }
            return true;
        } catch (error) {
            for (const [key, oldValue] of previous) {
                try {
                    if (oldValue == null) {
                        window.localStorage.removeItem(key);
                    } else {
                        window.localStorage.setItem(key, oldValue);
                    }
                } catch (rollbackError) {
                    // 回滚尽力而为：保留可恢复的旧值，不掩盖失败结果
                }
            }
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

    const focusableSelector = [
        "a[href]",
        "button:not([disabled])",
        "input:not([disabled])",
        "select:not([disabled])",
        "textarea:not([disabled])",
        "[tabindex]:not([tabindex='-1'])"
    ].join(", ");

    const modalRegistry = new Map();
    const nonInteractiveTags = new Set(["SCRIPT", "STYLE", "LINK", "TEMPLATE"]);

    function markBackgroundInert(dialog) {
        const layer = typeof dialog.closest === "function" ? dialog.closest(".modal-layer") : null;
        const start = layer || dialog;
        const inerted = [];
        let current = start;
        while (current && current !== document.body && current.parentElement) {
            const parent = current.parentElement;
            for (const sibling of Array.from(parent.children || [])) {
                if (sibling === current || typeof sibling.setAttribute !== "function") {
                    continue;
                }
                if (nonInteractiveTags.has(String(sibling.tagName || "").toUpperCase())) {
                    continue;
                }
                if (typeof sibling.hasAttribute === "function" && sibling.hasAttribute("inert")) {
                    continue;
                }
                sibling.setAttribute("inert", "");
                inerted.push(sibling);
            }
            current = parent;
        }
        return inerted;
    }

    function releaseBackgroundInert(entry) {
        if (!entry || !entry.inerted) {
            return;
        }
        for (const element of entry.inerted) {
            if (typeof element.removeAttribute === "function") {
                element.removeAttribute("inert");
            }
        }
        entry.inerted = [];
    }

    function getFocusableElements(container) {
        return Array.from(container.querySelectorAll(focusableSelector)).filter((element) => {
            return element.getClientRects().length > 0;
        });
    }

    function resolveReturnFocus() {
        const active = document.activeElement;
        if (!(active instanceof HTMLElement)) {
            return null;
        }
        if (!active.closest(".modal-layer")) {
            return active;
        }
        const entries = Array.from(modalRegistry.values());
        for (let index = entries.length - 1; index >= 0; index--) {
            const candidate = entries[index].returnFocus;
            if (candidate && document.contains(candidate) && !candidate.closest(".modal-layer")) {
                return candidate;
            }
        }
        return null;
    }

    function handleModalKeyDown(event) {
        if (event.isComposing) {
            event.stopPropagation();
            return;
        }
        if (modalRegistry.size === 0) {
            return;
        }
        const entries = Array.from(modalRegistry.entries());
        const [dialogId, entry] = entries[entries.length - 1];
        const dialog = document.getElementById(dialogId);
        if (!dialog) {
            return;
        }

        if (event.key === "Escape" || event.key === "Esc") {
            event.preventDefault();
            event.stopPropagation();
            if (entry.dotNetRef) {
                entry.dotNetRef.invokeMethodAsync("RequestCloseFromJsAsync").catch(() => {});
            }
            return;
        }

        if (event.key !== "Tab") {
            return;
        }

        const focusable = getFocusableElements(dialog);
        if (focusable.length === 0) {
            event.preventDefault();
            dialog.focus();
            return;
        }

        const first = focusable[0];
        const last = focusable[focusable.length - 1];
        const active = document.activeElement;
        // 容器本身（tabindex="-1"）承接弹窗空白处点击，视为陷阱外，避免 Shift+Tab 逃逸
        const inside = dialog.contains(active) && active !== dialog;
        if (event.shiftKey) {
            if (!inside || active === first) {
                event.preventDefault();
                last.focus();
            }
        } else if (!inside || active === last) {
            event.preventDefault();
            first.focus();
        }
    }

    function openModal(dialogId, dotNetRef) {
        const dialog = document.getElementById(dialogId);
        if (!dialog) {
            return false;
        }

        const existing = modalRegistry.get(dialogId);
        if (existing) {
            existing.dotNetRef = dotNetRef;
            return true;
        }

        modalRegistry.set(dialogId, {
            dotNetRef,
            returnFocus: resolveReturnFocus(),
            inerted: markBackgroundInert(dialog)
        });
        if (modalRegistry.size === 1) {
            document.addEventListener("keydown", handleModalKeyDown, true);
        }
        return true;
    }

    function closeModal(dialogId) {
        const entry = modalRegistry.get(dialogId);
        if (!entry) {
            return false;
        }

        modalRegistry.delete(dialogId);
        releaseBackgroundInert(entry);
        if (modalRegistry.size === 0) {
            document.removeEventListener("keydown", handleModalKeyDown, true);
            const target = entry.returnFocus;
            if (target && document.contains(target) && !target.hasAttribute("disabled") && typeof target.focus === "function") {
                target.focus();
            }
        }
        return true;
    }

    window.jls = {
        copyText,
        getPref,
        setPref,
        setPrefs,
        initTheme,
        toggleTheme,
        detachThemeListener,
        focusSelector,
        openModal,
        closeModal
    };
})();
