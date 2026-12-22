import fs from "node:fs";
import vm from "node:vm";

const interopUrl = new URL("../../../src/JetBrainsLicenseServer.Web/wwwroot/js/interop.js", import.meta.url);
const interopSource = fs.readFileSync(interopUrl, "utf8");

export class FakeElement {
    constructor(tagName, options = {}) {
        this.tagName = tagName.toUpperCase();
        this.id = options.id ?? "";
        this.className = options.className ?? "";
        this.attributes = new Map(Object.entries(options.attributes ?? {}));
        this.children = [];
        this.parentElement = null;
        this.ownerDocument = null;
        this.style = {};
        this.dataset = {};
        this.visible = options.visible ?? true;
        this.focused = false;
        this.selected = false;
    }

    appendChild(child) {
        child.parentElement = this;
        child.ownerDocument = this.ownerDocument;
        this.children.push(child);
        return child;
    }

    remove() {
        if (this.parentElement) {
            this.parentElement.children = this.parentElement.children.filter((child) => child !== this);
            this.parentElement = null;
        }
    }

    setAttribute(name, value) {
        this.attributes.set(name, String(value));
    }

    getAttribute(name) {
        return this.attributes.has(name) ? this.attributes.get(name) : null;
    }

    hasAttribute(name) {
        return this.attributes.has(name);
    }

    removeAttribute(name) {
        this.attributes.delete(name);
    }

    focus() {
        this.focused = true;
        if (this.ownerDocument) {
            this.ownerDocument.activeElement = this;
        }
    }

    select() {
        this.selected = true;
    }

    getClientRects() {
        return this.visible ? [{ width: 1, height: 1 }] : [];
    }

    contains(node) {
        if (node === this) {
            return true;
        }
        return this.children.some((child) => child.contains(node));
    }

    closest(selector) {
        let node = this;
        while (node) {
            if (matchesSelector(node, selector)) {
                return node;
            }
            node = node.parentElement;
        }
        return null;
    }

    querySelectorAll(selector) {
        const matches = [];
        const visit = (element) => {
            for (const child of element.children) {
                if (matchesSelector(child, selector)) {
                    matches.push(child);
                }
                visit(child);
            }
        };
        visit(this);
        return matches;
    }

    querySelector(selector) {
        return this.querySelectorAll(selector)[0] ?? null;
    }
}

function matchesSelector(element, selector) {
    return selector.split(",").some((part) => matchesDescendant(element, part.trim()));
}

function matchesDescendant(element, selector) {
    const chain = selector.split(/\s+/).filter(Boolean);
    if (chain.length === 0 || !matchesCompound(element, chain[chain.length - 1])) {
        return false;
    }
    let node = element.parentElement;
    for (let index = chain.length - 2; index >= 0; index--) {
        while (node && !matchesCompound(node, chain[index])) {
            node = node.parentElement;
        }
        if (!node) {
            return false;
        }
        node = node.parentElement;
    }
    return true;
}

function matchesCompound(element, compound) {
    let rest = compound;
    const notClauses = [...rest.matchAll(/:not\(([^)]+)\)/g)];
    for (const clause of notClauses) {
        if (matchesCompound(element, clause[1].trim())) {
            return false;
        }
    }
    rest = rest.replace(/:not\([^)]+\)/g, "");

    const idMatch = rest.match(/#([\w-]+)/);
    if (idMatch && element.id !== idMatch[1]) {
        return false;
    }
    rest = rest.replace(/#[\w-]+/g, "");

    const classes = element.className.split(/\s+/).filter(Boolean);
    for (const match of rest.matchAll(/\.([\w-]+)/g)) {
        if (!classes.includes(match[1])) {
            return false;
        }
    }
    rest = rest.replace(/\.[\w-]+/g, "");

    for (const match of rest.matchAll(/\[([\w-]+)(?:=(?:'([^']*)'|"([^"]*)"|([^\]]*)))?\]/g)) {
        const name = match[1];
        const value = match[2] ?? match[3] ?? match[4];
        if (!element.hasAttribute(name)) {
            return false;
        }
        if (value !== undefined && element.getAttribute(name) !== value) {
            return false;
        }
    }
    rest = rest.replace(/\[[^\]]*\]/g, "").trim();

    return rest === "" || rest === "*" || element.tagName.toLowerCase() === rest.toLowerCase();
}

function createDocument() {
    const documentElement = new FakeElement("html");
    const body = new FakeElement("body");
    documentElement.appendChild(body);

    const listeners = new Map();
    const document = {
        documentElement,
        body,
        activeElement: body,
        execCommand: () => false,
        createElement(tagName) {
            const element = new FakeElement(tagName);
            element.ownerDocument = document;
            return element;
        },
        getElementById(id) {
            const stack = [documentElement];
            while (stack.length > 0) {
                const node = stack.pop();
                if (node.id === id) {
                    return node;
                }
                stack.push(...node.children);
            }
            return null;
        },
        querySelector(selector) {
            return documentElement.querySelector(selector);
        },
        querySelectorAll(selector) {
            return documentElement.querySelectorAll(selector);
        },
        contains(node) {
            return documentElement.contains(node);
        },
        addEventListener(type, handler) {
            if (!listeners.has(type)) {
                listeners.set(type, []);
            }
            listeners.get(type).push(handler);
        },
        removeEventListener(type, handler) {
            const handlers = listeners.get(type) ?? [];
            listeners.set(type, handlers.filter((candidate) => candidate !== handler));
        },
        listenerCount(type) {
            return (listeners.get(type) ?? []).length;
        },
        fire(type, event) {
            for (const handler of [...(listeners.get(type) ?? [])]) {
                handler(event);
            }
        }
    };
    documentElement.ownerDocument = document;
    body.ownerDocument = document;
    return document;
}

export function createStorage(initial = {}, failingKeys = []) {
    const data = new Map(Object.entries(initial));
    const failing = new Set(failingKeys);
    return {
        getItem(key) {
            return data.has(key) ? data.get(key) : null;
        },
        setItem(key, value) {
            if (failing.has(key)) {
                throw new Error(`setItem failed: ${key}`);
            }
            data.set(key, String(value));
        },
        removeItem(key) {
            data.delete(key);
        }
    };
}

export function createMatchMedia(initialMatches) {
    const listeners = [];
    const query = {
        matches: initialMatches,
        addEventListener(type, handler) {
            if (type === "change") {
                listeners.push(handler);
            }
        },
        removeEventListener(type, handler) {
            const index = listeners.indexOf(handler);
            if (index >= 0) {
                listeners.splice(index, 1);
            }
        },
        listenerCount() {
            return listeners.length;
        },
        setMatches(matches) {
            query.matches = matches;
            for (const handler of [...listeners]) {
                handler({ matches });
            }
        }
    };
    return query;
}

export function loadInterop(options = {}) {
    const document = createDocument();
    if (options.setup) {
        options.setup(document);
    }
    const storage = options.storage ?? createStorage();
    const media = options.media ?? createMatchMedia(false);
    const clipboardWrites = [];
    const navigator = {
        clipboard: {
            async writeText(value) {
                clipboardWrites.push(value);
            }
        }
    };
    const window = {
        localStorage: storage,
        matchMedia: () => media
    };
    const context = vm.createContext({
        window,
        document,
        navigator,
        HTMLElement: FakeElement,
        console
    });
    vm.runInContext(interopSource, context, { filename: "interop.js" });
    return { jls: window.jls, window, document, storage, media, navigator, clipboardWrites };
}

export function addThemeButton(document) {
    const button = document.createElement("button");
    button.setAttribute("data-theme-toggle", "");
    document.body.appendChild(button);
    return button;
}

export function createDotNetRef() {
    const calls = [];
    return {
        calls,
        invokeMethodAsync(method, ...args) {
            calls.push([method, ...args]);
            return Promise.resolve();
        }
    };
}

export function createKeyEvent(key, options = {}) {
    let prevented = false;
    let stopped = false;
    return {
        key,
        shiftKey: options.shiftKey ?? false,
        isComposing: options.isComposing ?? false,
        preventDefault() {
            prevented = true;
        },
        stopPropagation() {
            stopped = true;
        },
        get prevented() {
            return prevented;
        },
        get stopped() {
            return stopped;
        }
    };
}

export function buildModalScenario(document, { existingInert = false } = {}) {
    const page = document.createElement("div");
    page.className = "page-content";
    if (existingInert) {
        page.setAttribute("inert", "");
    }

    const main = document.createElement("main");
    main.id = "main-content";
    main.appendChild(page);

    const layer = document.createElement("div");
    layer.className = "modal-layer";
    const backdrop = document.createElement("div");
    backdrop.className = "modal-backdrop";
    const dialog = document.createElement("div");
    dialog.id = "modal-1";
    dialog.className = "modal-frame";
    dialog.setAttribute("tabindex", "-1");
    const closeButton = document.createElement("button");
    const textInput = document.createElement("input");
    dialog.appendChild(closeButton);
    dialog.appendChild(textInput);
    layer.appendChild(backdrop);
    layer.appendChild(dialog);
    main.appendChild(layer);

    const header = document.createElement("header");
    header.className = "site-header";
    const shell = document.createElement("div");
    shell.className = "site-shell";
    shell.appendChild(header);
    shell.appendChild(main);
    document.body.appendChild(shell);

    return { page, main, layer, backdrop, dialog, closeButton, textInput, header, shell };
}
