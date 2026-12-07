// Theme state, inline-photo rich-text editor bridge, and file download helper for Keepsake.
window.keepsakeTheme = {
    get() {
        return document.documentElement.dataset.theme === "dark" ? "dark" : "light";
    },

    apply(theme) {
        const resolved = theme === "dark" ? "dark" : "light";
        document.documentElement.dataset.theme = resolved;
        document.documentElement.classList.toggle("dark", resolved === "dark");
        try {
            localStorage.setItem("keepsake-theme", resolved);
        } catch {
            // Ignore storage blocks in private browsing.
        }
        return resolved;
    },

    toggle() {
        const next = this.get() === "dark" ? "light" : "dark";
        return this.apply(next);
    }
};

window.keepsakeEditor = {
    init(el, initialHtml, dotNetRef) {
        if (!el) return;

        // Track dotNetRef and saved caret/range independently so parent re-renders never wipe DOM input.
        const state = el._keepsakeState || {
            timer: null,
            savedRange: null,
            isComposing: false,
            dotNetRef: null
        };
        state.dotNetRef = dotNetRef;
        el._keepsakeState = state;

        el.innerHTML = initialHtml || "";
        this._decorateFigures(el);
        this._syncEmpty(el);

        if (el._keepsakeBound) return;
        el._keepsakeBound = true;

        const notify = () => {
            const ref = el._keepsakeState?.dotNetRef;
            if (!ref) return;
            this._syncEmpty(el);
            ref.invokeMethodAsync("OnEditorInput", this.getHtml(el)).catch(() => {});
        };

        const captureSelection = () => {
            const sel = window.getSelection();
            if (!sel || sel.rangeCount === 0) return;
            const range = sel.getRangeAt(0);
            if (el.contains(range.commonAncestorContainer)) {
                el._keepsakeState.savedRange = range.cloneRange();
            }
        };

        el.addEventListener("compositionstart", () => {
            el._keepsakeState.isComposing = true;
        });

        el.addEventListener("compositionend", () => {
            el._keepsakeState.isComposing = false;
            clearTimeout(el._keepsakeState.timer);
            el._keepsakeState.timer = setTimeout(notify, 180);
        });

        el.addEventListener("input", () => {
            captureSelection();
            this._syncEmpty(el);
            if (el._keepsakeState.isComposing) return;
            clearTimeout(el._keepsakeState.timer);
            el._keepsakeState.timer = setTimeout(notify, 250);
        });

        el.addEventListener("keyup", captureSelection);
        el.addEventListener("mouseup", captureSelection);
        el.addEventListener("touchend", captureSelection);

        el.addEventListener("blur", (e) => {
            captureSelection();
            // Do not hijack focus when user clicks toolbar buttons inside parent wrapper.
            if (e.relatedTarget && el.contains(e.relatedTarget)) return;
            clearTimeout(el._keepsakeState.timer);
            notify();
        });

        el.addEventListener("keydown", (e) => {
            if ((e.metaKey || e.ctrlKey) && e.key.toLowerCase() === "s") {
                e.preventDefault();
                clearTimeout(el._keepsakeState.timer);
                const ref = el._keepsakeState?.dotNetRef;
                if (ref) {
                    ref.invokeMethodAsync("OnEditorSaveShortcut", this.getHtml(el)).catch(() => {});
                }
            }
        });

        el.addEventListener("click", (e) => {
            const removeBtn = e.target.closest("[data-editor-ui='remove-photo']");
            if (!removeBtn) return;

            e.preventDefault();
            e.stopPropagation();

            const fig = removeBtn.closest("figure[data-photo-id]");
            const photoId = fig?.getAttribute("data-photo-id");
            if (fig) {
                fig.remove();
            }
            this._syncEmpty(el);

            const clean = this.getHtml(el);
            const ref = el._keepsakeState?.dotNetRef;
            if (ref && photoId) {
                ref.invokeMethodAsync("OnInlinePhotoRemoveRequested", photoId, clean).catch(() => {});
            } else if (ref) {
                ref.invokeMethodAsync("OnEditorInput", clean).catch(() => {});
            }
        });
    },

    resetHtml(el, html) {
        if (!el) return;
        el.innerHTML = html || "";
        this._decorateFigures(el);
        this._syncEmpty(el);
    },

    saveSelection(el) {
        if (!el || !el._keepsakeState) return;
        const sel = window.getSelection();
        if (sel && sel.rangeCount > 0) {
            const range = sel.getRangeAt(0);
            if (el.contains(range.commonAncestorContainer)) {
                el._keepsakeState.savedRange = range.cloneRange();
            }
        }
    },

    getHtml(el) {
        if (!el) return "";
        const clone = el.cloneNode(true);
        clone.querySelectorAll("[data-editor-ui]").forEach((ui) => ui.remove());
        clone.querySelectorAll("figure").forEach((fig) => {
            fig.removeAttribute("contenteditable");
            fig.classList.remove("entry-photo-block");
            const img = fig.querySelector(".entry-photo-frame img") || fig.querySelector("img");
            const cap = fig.querySelector("figcaption");
            const captionText = cap ? cap.textContent.trim() : "";

            fig.innerHTML = "";
            if (img) {
                fig.appendChild(img);
            }
            if (captionText) {
                const cleanCap = document.createElement("figcaption");
                cleanCap.textContent = captionText;
                fig.appendChild(cleanCap);
            }
        });
        return clone.innerHTML;
    },

    exec(el, command, value) {
        if (!el) return "";
        el.focus();
        document.execCommand("defaultParagraphSeparator", false, "p");
        document.execCommand(command, false, value ?? null);
        this._syncEmpty(el);
        return this.getHtml(el);
    },

    applyInlineStyle(el, styleProp, styleValue) {
        if (!el) return "";
        el.focus();

        const selection = window.getSelection();
        if (!selection) return this.getHtml(el);

        const saved = el._keepsakeState?.savedRange;
        if (saved && el.contains(saved.commonAncestorContainer)) {
            selection.removeAllRanges();
            selection.addRange(saved);
        }

        if (selection.rangeCount === 0) return this.getHtml(el);

        const marker = "__keepsake_style_marker__";
        document.execCommand("fontName", false, marker);

        const markedNodes = el.querySelectorAll(`font[face="${marker}"]`);
        markedNodes.forEach((fontNode) => {
            const span = document.createElement("span");
            span.style[styleProp] = styleValue;
            while (fontNode.firstChild) {
                span.appendChild(fontNode.firstChild);
            }
            fontNode.replaceWith(span);
        });

        this.saveSelection(el);
        return this.getHtml(el);
    },

    insertPhoto(el, photoId, signedUrl, fileName, caption) {
        if (!el) return "";

        const fig = this._buildFigureElement(photoId, signedUrl, fileName, caption || "", "left");
        const trailingLine = document.createElement("p");
        trailingLine.appendChild(document.createElement("br"));

        const state = el._keepsakeState;
        const sel = window.getSelection();
        let inserted = false;

        if (state?.savedRange && el.contains(state.savedRange.commonAncestorContainer)) {
            const range = state.savedRange;
            range.collapse(false);

            // Insert at block boundary so figures never nest inside <p> text runs.
            let anchorBlock = range.startContainer;
            while (anchorBlock && anchorBlock !== el && anchorBlock.parentNode !== el) {
                anchorBlock = anchorBlock.parentNode;
            }

            if (anchorBlock && anchorBlock.parentNode === el) {
                anchorBlock.after(fig, trailingLine);
            } else {
                el.appendChild(fig);
                el.appendChild(trailingLine);
            }
            inserted = true;
        }

        if (!inserted) {
            el.appendChild(fig);
            el.appendChild(trailingLine);
        }

        el.focus();
        if (sel) {
            const nextRange = document.createRange();
            nextRange.setStart(trailingLine, 0);
            nextRange.collapse(true);
            sel.removeAllRanges();
            sel.addRange(nextRange);
            if (state) state.savedRange = nextRange.cloneRange();
        }

        this._syncEmpty(el);
        return this.getHtml(el);
    },

    _decorateFigures(el) {
        if (!el) return;
        el.querySelectorAll("figure[data-photo-id]").forEach((existing) => {
            const photoId = existing.getAttribute("data-photo-id") || "";
            const wrap = existing.getAttribute("data-wrap") || "none";
            const img = existing.querySelector("img");
            const signedUrl = img?.getAttribute("src") || "";
            const fileName = img?.getAttribute("alt") || "Attached photo";
            const caption = existing.querySelector("figcaption")?.textContent?.trim() || "";
            const rebuilt = this._buildFigureElement(photoId, signedUrl, fileName, caption, wrap);
            existing.replaceWith(rebuilt);
        });
    },

    _buildFigureElement(photoId, signedUrl, altText, caption, wrap = "none") {
        const fig = document.createElement("figure");
        fig.setAttribute("data-photo-id", photoId);
        const normalizedWrap = (wrap === "left" || wrap === "right") ? wrap : "none";
        fig.setAttribute("data-wrap", normalizedWrap);
        fig.setAttribute("contenteditable", "false");
        fig.className = "entry-photo-block";

        const card = document.createElement("div");
        card.className = "entry-photo-card";

        const frame = document.createElement("div");
        frame.className = "entry-photo-frame";

        const img = document.createElement("img");
        img.setAttribute("data-photo-id", photoId);
        if (signedUrl) img.setAttribute("src", signedUrl);
        img.setAttribute("alt", caption || altText || "Journal photo");
        img.loading = "lazy";
        frame.appendChild(img);

        const footer = document.createElement("div");
        footer.className = "entry-photo-footer";

        const cap = document.createElement("figcaption");
        cap.setAttribute("contenteditable", "true");
        cap.setAttribute("data-placeholder", "Add a caption...");
        cap.className = "entry-photo-caption";
        cap.textContent = caption || "";
        cap.addEventListener("keydown", (e) => {
            if (e.key === "Enter") {
                e.preventDefault();
                cap.blur();
            }
        });
        cap.addEventListener("input", () => {
            const editor = fig.closest("[role='textbox']");
            if (!editor) return;
            img.setAttribute("alt", cap.textContent.trim() || altText || "Journal photo");
            clearTimeout(editor._keepsakeState?.timer);
            editor._keepsakeState.timer = setTimeout(() => {
                editor._keepsakeState?.dotNetRef?.invokeMethodAsync("OnEditorInput", this.getHtml(editor)).catch(() => {});
            }, 250);
        });

        const wrapLabels = { left: "Wrap: Left", right: "Wrap: Right", none: "Block" };
        const wrapCycle = { left: "right", right: "none", none: "left" };
        const wrapBtn = document.createElement("button");
        wrapBtn.type = "button";
        wrapBtn.setAttribute("data-editor-ui", "wrap-photo");
        wrapBtn.setAttribute("aria-label", "Change image text wrapping");
        wrapBtn.title = "Toggle image text wrapping (Left / Right / Block)";
        wrapBtn.className = "entry-photo-wrap";
        wrapBtn.textContent = wrapLabels[normalizedWrap];
        wrapBtn.addEventListener("click", (e) => {
            e.preventDefault();
            e.stopPropagation();
            const current = fig.getAttribute("data-wrap") || "none";
            const next = wrapCycle[current] || "left";
            fig.setAttribute("data-wrap", next);
            wrapBtn.textContent = wrapLabels[next];
            const editor = fig.closest("[role='textbox']");
            if (editor) {
                editor._keepsakeState?.dotNetRef?.invokeMethodAsync("OnEditorInput", this.getHtml(editor)).catch(() => {});
            }
        });

        const removeBtn = document.createElement("button");
        removeBtn.type = "button";
        removeBtn.setAttribute("data-editor-ui", "remove-photo");
        removeBtn.setAttribute("aria-label", "Remove photo from page");
        removeBtn.title = "Remove photo";
        removeBtn.className = "entry-photo-remove";
        removeBtn.innerHTML = `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M18 6 6 18"/><path d="m6 6 12 12"/></svg>`;

        footer.appendChild(cap);
        footer.appendChild(wrapBtn);
        footer.appendChild(removeBtn);
        card.appendChild(frame);
        card.appendChild(footer);
        fig.appendChild(card);
        return fig;
    },

    _syncEmpty(el) {
        const hasImg = el.querySelector("img") !== null;
        const text = (el.textContent || "").replace(/\u00a0/g, "").trim();
        el.dataset.empty = (!hasImg && text.length === 0) ? "true" : "false";
    }
};

window.keepsakeFiles = {
    downloadBytes(fileName, contentType, bytes) {
        const blob = new Blob([bytes], { type: contentType });
        const url = URL.createObjectURL(blob);
        const link = document.createElement("a");
        link.href = url;
        link.download = fileName;
        document.body.appendChild(link);
        link.click();
        link.remove();
        setTimeout(() => URL.revokeObjectURL(url), 1000);
    },

    async downloadStream(fileName, contentType, streamRef) {
        const buffer = await streamRef.arrayBuffer();
        const blob = new Blob([buffer], { type: contentType });
        const url = URL.createObjectURL(blob);
        const link = document.createElement("a");
        link.href = url;
        link.download = fileName;
        document.body.appendChild(link);
        link.click();
        link.remove();
        setTimeout(() => URL.revokeObjectURL(url), 1000);
    }
};


// Appended Paper & Ink helpers (existing functions above preserved intact).
window.keepsakeThemeCycle = {
    getMode() {
        try {
            const saved = localStorage.getItem("keepsake-theme");
            if (saved === "light" || saved === "dark" || saved === "system") return saved;
        } catch {
            // Ignore storage restrictions.
        }
        return "system";
    },

    resolve(mode) {
        if (mode === "light" || mode === "dark") return mode;
        return window.matchMedia && window.matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light";
    },

    applyMode(mode) {
        const safeMode = (mode === "light" || mode === "dark") ? mode : "system";
        const resolved = this.resolve(safeMode);
        document.documentElement.dataset.themeMode = safeMode;
        document.documentElement.dataset.theme = resolved;
        document.documentElement.classList.toggle("dark", resolved === "dark");
        try {
            localStorage.setItem("keepsake-theme", safeMode);
        } catch {
            // Ignore private browsing errors.
        }
        return safeMode;
    },

    cycle() {
        const current = this.getMode();
        const next = current === "system" ? "light" : current === "light" ? "dark" : "system";
        return this.applyMode(next);
    }
};

window.keepsakeA11y = {
    _focusStack: [],

    saveTriggerFocus() {
        if (document.activeElement instanceof HTMLElement) {
            this._focusStack.push(document.activeElement);
        }
    },

    restoreTriggerFocus() {
        const el = this._focusStack.pop();
        if (el && el.isConnected) {
            el.focus();
        }
    },

    trapTabKey(dialogEl, event) {
        if (!dialogEl || event.key !== "Tab") return;
        const focusables = Array.from(dialogEl.querySelectorAll(
            'a[href], button:not([disabled]), textarea:not([disabled]), input:not([disabled]), select:not([disabled]), [tabindex]:not([tabindex="-1"])'
        )).filter((el) => el.offsetParent !== null);

        if (focusables.length === 0) {
            event.preventDefault();
            return;
        }

        const first = focusables[0];
        const last = focusables[focusables.length - 1];
        if (event.shiftKey && (document.activeElement === first || document.activeElement === dialogEl)) {
            event.preventDefault();
            last.focus();
        } else if (!event.shiftKey && document.activeElement === last) {
            event.preventDefault();
            first.focus();
        }
    },

    focusDialogFirst(dialogEl) {
        if (!dialogEl) return;
        const first = dialogEl.querySelector(
            'button:not([disabled]), input:not([disabled]), textarea:not([disabled]), select:not([disabled]), [href], [tabindex]:not([tabindex="-1"])'
        );
        if (first instanceof HTMLElement) first.focus();
        else dialogEl.focus();
    },

    initModalKeyTrap(dialogEl) {
        if (!dialogEl || dialogEl._trapBound) return;
        dialogEl._trapBound = true;
        dialogEl.addEventListener("keydown", (e) => this.trapTabKey(dialogEl, e));
    }
};

window.keepsakeSystemMediaWatcher = {
    attach() {
        if (this._bound || !window.matchMedia) return;
        this._bound = true;
        const mq = window.matchMedia("(prefers-color-scheme: dark)");
        mq.addEventListener("change", () => {
            if (window.keepsakeThemeCycle.getMode() === "system") {
                window.keepsakeThemeCycle.applyMode("system");
            }
        });
    }
};
window.keepsakeSystemMediaWatcher.attach();


window.keepsakePhotoObserver = {
    attach(editorEl) {
        if (!editorEl || editorEl._photoObserverBound) return;
        editorEl._photoObserverBound = true;

        const wireImg = (img) => {
            if (!img || img._keepsakePhotoWired) return;
            img._keepsakePhotoWired = true;
            const frame = img.closest(".entry-photo-frame");
            if (!frame) return;

            const showFallback = () => {
                frame.classList.remove("skeleton-loading");
                if (frame.querySelector("[data-photo-fallback]")) return;
                img.style.display = "none";

                const box = document.createElement("div");
                box.setAttribute("data-photo-fallback", "true");
                box.setAttribute("data-editor-ui", "fallback");
                box.className = "flex h-full w-full flex-col items-center justify-center gap-2 border border-dashed border-border-strong p-4 text-center text-sm text-ink-soft";
                box.innerHTML = `
                    <svg viewBox="0 0 24 24" width="24" height="24" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">
                        <rect x="3" y="3" width="18" height="18" rx="2"/><circle cx="9" cy="9" r="2"/><path d="m21 15-3.086-3.086a2 2 0 0 0-2.828 0L6 21"/>
                    </svg>
                    <span>Photo unavailable</span>`;

                const retryBtn = document.createElement("button");
                retryBtn.type = "button";
                retryBtn.setAttribute("data-editor-ui", "retry");
                retryBtn.className = "btn-secondary min-h-11 px-3 text-xs";
                retryBtn.textContent = "Retry";
                retryBtn.addEventListener("click", (ev) => {
                    ev.preventDefault();
                    ev.stopPropagation();
                    box.remove();
                    img.style.display = "block";
                    frame.classList.add("skeleton-loading");
                    const currentSrc = img.getAttribute("src");
                    if (currentSrc) {
                        const sep = currentSrc.includes("?") ? "&" : "?";
                        img.setAttribute("src", currentSrc.replace(/([?&])_retry=\d+/g, "") + `${sep}_retry=${Date.now()}`);
                    } else {
                        showFallback();
                    }
                });

                box.appendChild(retryBtn);
                frame.appendChild(box);
            };

            const onLoaded = () => {
                frame.classList.remove("skeleton-loading");
                img.style.display = "block";
            };

            if (!img.getAttribute("src")) {
                showFallback();
            } else if (!img.complete) {
                frame.classList.add("skeleton-loading");
            } else if (img.naturalWidth === 0) {
                showFallback();
            }

            img.addEventListener("load", onLoaded);
            img.addEventListener("error", showFallback);
        };

        editorEl.querySelectorAll(".entry-photo-frame img").forEach(wireImg);
        const obs = new MutationObserver(() => {
            editorEl.querySelectorAll(".entry-photo-frame img").forEach(wireImg);
        });
        obs.observe(editorEl, { childList: true, subtree: true });
    }
};

window.keepsakeA11yMenu = {
    initMenu(menuEl) {
        if (!menuEl || menuEl._menuBound) return;
        menuEl._menuBound = true;
        menuEl.addEventListener("keydown", (event) => {
            const items = Array.from(menuEl.querySelectorAll('[role="menuitem"]:not([disabled])'));
            if (items.length === 0) return;

            const currentIndex = items.indexOf(document.activeElement);
            if (event.key === "ArrowDown") {
                event.preventDefault();
                const next = currentIndex < 0 ? 0 : (currentIndex + 1) % items.length;
                items[next].focus();
            } else if (event.key === "ArrowUp") {
                event.preventDefault();
                const prev = currentIndex <= 0 ? items.length - 1 : currentIndex - 1;
                items[prev].focus();
            } else if (event.key === "Home") {
                event.preventDefault();
                items[0].focus();
            } else if (event.key === "End") {
                event.preventDefault();
                items[items.length - 1].focus();
            }
        });
    },

    focusFirstItem(menuEl) {
        if (!menuEl) return;
        const first = menuEl.querySelector('[role="menuitem"]:not([disabled])');
        if (first instanceof HTMLElement) first.focus();
    }
};

window.keepsakeLanding = {
    _state: null,

    init(dotNetRef) {
        this.dispose();

        const reduced = window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches;
        const navWrap = document.querySelector("[data-landing-nav]");
        const navLinks = Array.from(document.querySelectorAll("[data-nav-section]"));
        const stage = document.querySelector("[data-lp-stage]");
        const cleanups = [];

        if (navWrap) {
            const syncScroll = () => {
                navWrap.classList.toggle("is-scrolled", window.scrollY > 12);
            };
            syncScroll();
            window.addEventListener("scroll", syncScroll, { passive: true });
            cleanups.push(() => window.removeEventListener("scroll", syncScroll));
        }

        if (navLinks.length > 0 && "IntersectionObserver" in window) {
            const sectionMap = new Map();
            navLinks.forEach((link) => {
                const id = link.getAttribute("data-nav-section");
                const sec = id ? document.getElementById(id) : null;
                if (sec) sectionMap.set(sec, link);
            });

            if (sectionMap.size > 0) {
                const navObserver = new IntersectionObserver((entries) => {
                    const visible = entries
                        .filter((e) => e.isIntersecting)
                        .sort((a, b) => b.intersectionRatio - a.intersectionRatio)[0];
                    if (!visible) return;
                    const activeLink = sectionMap.get(visible.target);
                    navLinks.forEach((l) => l.classList.toggle("is-active", l === activeLink));
                }, { rootMargin: "-25% 0px -55% 0px", threshold: [0.1, 0.35] });

                sectionMap.forEach((_, sec) => navObserver.observe(sec));
                cleanups.push(() => navObserver.disconnect());
            }
        }

        if (!reduced && stage && window.matchMedia && window.matchMedia("(hover: hover) and (pointer: fine)").matches) {
            let rafId = 0;
            let px = 0;
            let py = 0;

            const commit = () => {
                rafId = 0;
                stage.style.setProperty("--lp-px", px.toFixed(3));
                stage.style.setProperty("--lp-py", py.toFixed(3));
            };

            const onMove = (e) => {
                const rect = stage.getBoundingClientRect();
                if (!rect.width || !rect.height) return;
                px = Math.max(-1, Math.min(1, ((e.clientX - rect.left) / rect.width - 0.5) * 2));
                py = Math.max(-1, Math.min(1, ((e.clientY - rect.top) / rect.height - 0.5) * 2));
                if (!rafId) rafId = window.requestAnimationFrame(commit);
            };

            const onLeave = () => {
                px = 0;
                py = 0;
                if (!rafId) rafId = window.requestAnimationFrame(commit);
            };

            stage.addEventListener("pointermove", onMove, { passive: true });
            stage.addEventListener("pointerleave", onLeave);
            cleanups.push(() => {
                if (rafId) window.cancelAnimationFrame(rafId);
                stage.removeEventListener("pointermove", onMove);
                stage.removeEventListener("pointerleave", onLeave);
                stage.style.removeProperty("--lp-px");
                stage.style.removeProperty("--lp-py");
            });
        }

        if (dotNetRef) {
            const onKeyDown = (e) => {
                if (window.location.pathname !== "/welcome") return;
                if ((e.metaKey || e.ctrlKey) && e.key.toLowerCase() === "s") {
                    e.preventDefault();
                    dotNetRef.invokeMethodAsync("OnLandingSaveShortcut").catch(() => {});
                }
            };
            window.addEventListener("keydown", onKeyDown);
            cleanups.push(() => window.removeEventListener("keydown", onKeyDown));
        }

        this._state = { cleanups };
    },

    dispose() {
        if (!this._state) return;
        this._state.cleanups.forEach((fn) => {
            try { fn(); } catch { /* ignore cleanup errors on unmount */ }
        });
        this._state = null;
    },

    scrollToSection(sectionId) {
        if (!sectionId) return;
        const target = document.getElementById(sectionId);
        if (!target) return;
        const reduced = window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches;
        target.scrollIntoView({ behavior: reduced ? "auto" : "smooth", block: "start" });
        if (window.location.pathname === "/welcome" && window.location.hash !== `#${sectionId}`) {
            history.replaceState(null, "", `/welcome#${sectionId}`);
        }
    }
};

window.keepsakeAuth = {
    consumeRecoveryHash() {
        const rawHash = window.location.hash || "";
        if (!rawHash.startsWith("#")) return null;
        const params = new URLSearchParams(rawHash.slice(1));
        const accessToken = params.get("access_token") || "";
        const refreshToken = params.get("refresh_token") || "";
        const type = params.get("type") || "";
        const error = params.get("error_description") || params.get("error") || "";
        if (!accessToken && !error) return null;
        history.replaceState(null, "", window.location.pathname + window.location.search);
        return { accessToken, refreshToken, type, error };
    },

    hasRecoveryRedirect() {
        const rawHash = window.location.hash || "";
        if (!rawHash.includes("type=recovery")) return null;
        return rawHash;
    }
};
