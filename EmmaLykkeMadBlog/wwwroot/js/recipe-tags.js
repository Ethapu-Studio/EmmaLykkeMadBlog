(() => {
    "use strict";

    const triggerSelector = "[data-rt-trigger]";
    const panelSelector = "[data-rt-panel]";

    let active = null;
    let closeTimer = null;
    let frame = 0;

    const supportsPopover =
        typeof HTMLElement.prototype.showPopover === "function";

    function panelFor(trigger) {
        const id = trigger.getAttribute("popovertarget");
        return id ? document.getElementById(id) : null;
    }

    function isOpen(panel) {
        return supportsPopover
            ? panel.matches(":popover-open")
            : panel.classList.contains("rt-fallback-open");
    }

    function cancelClose() {
        clearTimeout(closeTimer);
        closeTimer = null;
    }

    function position(trigger, panel) {
        if (!trigger.isConnected || !panel.isConnected) return;

        const margin = 12;
        const gap = 6;
        const viewport = window.visualViewport;

        const leftEdge = viewport?.offsetLeft || 0;
        const topEdge = viewport?.offsetTop || 0;
        const width = viewport?.width || window.innerWidth;
        const height = viewport?.height || window.innerHeight;

        const rightEdge = leftEdge + width;
        const bottomEdge = topEdge + height;

        panel.style.maxWidth =
            `${Math.max(1, width - margin * 2)}px`;

        panel.style.maxHeight =
            `${Math.max(1, height - margin * 2)}px`;

        const anchor = trigger.getBoundingClientRect();
        const box = panel.getBoundingClientRect();

        let left = anchor.right - box.width;

        left = Math.max(
            leftEdge + margin,
            Math.min(left, rightEdge - box.width - margin)
        );

        let top = anchor.bottom + gap;

        const above = anchor.top - box.height - gap;

        if (
            top + box.height > bottomEdge - margin &&
            above >= topEdge + margin
        ) {
            top = above;
        }

        top = Math.max(
            topEdge + margin,
            Math.min(top, bottomEdge - box.height - margin)
        );

        panel.style.left = `${Math.round(left)}px`;
        panel.style.top = `${Math.round(top)}px`;
    }

    function closeActive(restoreFocus = false) {
        cancelClose();

        if (!active) return;

        const current = active;
        active = null;

        if (current.panel.isConnected && isOpen(current.panel)) {
            if (supportsPopover) {
                current.panel.hidePopover();
            } else {
                current.panel.classList.remove("rt-fallback-open");
            }
        }

        current.trigger.setAttribute("aria-expanded", "false");

        if (restoreFocus && current.trigger.isConnected) {
            current.trigger.focus({ preventScroll: true });
        }
    }

    function open(trigger, mode) {
        const panel = panelFor(trigger);

        if (!panel) return;

        cancelClose();

        if (active?.trigger === trigger && isOpen(panel)) {
            if (mode === "click") active.mode = "click";
            return;
        }

        closeActive();

        active = { trigger, panel, mode };

        panel.style.visibility = "hidden";

        if (supportsPopover) {
            if (!isOpen(panel)) panel.showPopover();
        } else {
            panel.classList.add("rt-fallback-open");
        }

        trigger.setAttribute("aria-expanded", "true");

        position(trigger, panel);

        panel.style.visibility = "";
    }

    function scheduleClose() {
        cancelClose();

        closeTimer = setTimeout(() => {
            if (!active || active.mode !== "hover") return;

            if (
                active.trigger.matches(":hover") ||
                active.panel.matches(":hover") ||
                active.panel.contains(document.activeElement)
            ) {
                return;
            }

            closeActive();
        }, 180);
    }

    // Keep card metadata and card dimensions unchanged.
    // Place the icon beside metadata when sufficient space exists.
    // Otherwise position it discreetly over the image.

    function placeCardControls() {
        document.querySelectorAll("[data-rt-card]").forEach(control => {
            const article = control.closest("article");
            const meta = article?.querySelector(".meta");
            const media = article?.querySelector(".media");

            if (!article || !meta) return;

            const articleBox = article.getBoundingClientRect();
            const metaBox = meta.getBoundingClientRect();

            const range = document.createRange();
            range.selectNodeContents(meta);

            const textBox = range.getBoundingClientRect();

            const remaining =
                articleBox.right - textBox.right;

            if (remaining >= 48) {
                control.style.top =
                    `${Math.max(
                        0,
                        metaBox.top -
                        articleBox.top +
                        (metaBox.height - 44) / 2
                    )}px`;

                control.style.right = "0";
            } else if (media) {
                const mediaBox = media.getBoundingClientRect();

                control.style.top =
                    `${Math.max(
                        0,
                        mediaBox.top - articleBox.top + 6
                    )}px`;

                control.style.right = "6px";
            }
        });
    }

    function scheduleLayout() {
        if (frame) return;

        frame = requestAnimationFrame(() => {
            frame = 0;

            placeCardControls();

            if (active) {
                if (
                    !active.trigger.isConnected ||
                    !active.panel.isConnected ||
                    !isOpen(active.panel)
                ) {
                    closeActive();
                } else {
                    position(active.trigger, active.panel);
                }
            }
        });
    }

    document.addEventListener("click", event => {
        if (!(event.target instanceof Element)) return;

        const trigger = event.target.closest(triggerSelector);

        if (trigger) {
            event.preventDefault();

            if (
                active?.trigger === trigger &&
                isOpen(active.panel)
            ) {
                if (active.mode === "hover") {
                    active.mode = "click";
                } else {
                    closeActive();
                }
            } else {
                open(trigger, "click");
            }

            return;
        }

        const reset = event.target.closest("[data-rt-reset]");

        if (reset) {
            const panel = reset.closest(panelSelector);

            panel?.querySelectorAll('input[name="tag"]')
                .forEach(input => {
                    input.checked = false;
                });

            return;
        }

        if (
            active &&
            !active.panel.contains(event.target) &&
            !active.trigger.contains(event.target)
        ) {
            closeActive();
        }
    });

    document.addEventListener("pointerover", event => {
        if (
            event.pointerType !== "mouse" ||
            !(event.target instanceof Element)
        ) return;

        const trigger = event.target.closest(
            "[data-rt-trigger][data-rt-hover]"
        );

        if (trigger) {
            if (
                active?.mode === "click" &&
                active.trigger !== trigger
            ) return;

            cancelClose();
            open(trigger, "hover");
            return;
        }

        if (active?.panel.contains(event.target)) {
            cancelClose();
        }
    });

    document.addEventListener("pointerout", event => {
        if (
            event.pointerType !== "mouse" ||
            !active ||
            active.mode !== "hover" ||
            !(event.target instanceof Element)
        ) return;

        if (
            active.trigger.contains(event.target) ||
            active.panel.contains(event.target)
        ) {
            scheduleClose();
        }
    });

    document.addEventListener("keydown", event => {
        if (event.key === "Escape" && active) {
            event.preventDefault();
            closeActive(true);
            return;
        }

        if (
            event.key === "ArrowDown" &&
            active &&
            event.target === active.trigger
        ) {
            const first = active.panel.querySelector(
                "a[href], input, button"
            );

            if (first) {
                event.preventDefault();
                first.focus();
            }
        }
    });

    document.addEventListener("focusin", event => {
        if (!active) return;

        if (
            active.trigger.contains(event.target) ||
            active.panel.contains(event.target)
        ) {
            cancelClose();
        } else {
            closeActive();
        }
    });

    // Synchronize native light-dismiss with the button state.

    document.addEventListener("toggle", event => {
        if (
            active &&
            event.target === active.panel &&
            !isOpen(active.panel)
        ) {
            active.trigger.setAttribute("aria-expanded", "false");
            active = null;
        }
    }, true);

    window.addEventListener("resize", scheduleLayout, {
        passive: true
    });

    window.addEventListener("scroll", scheduleLayout, {
        passive: true,
        capture: true
    });

    window.visualViewport?.addEventListener(
        "resize", scheduleLayout
    );

    window.visualViewport?.addEventListener(
        "scroll", scheduleLayout
    );

    function start() {
        new MutationObserver(scheduleLayout).observe(
            document.body,
            {
                childList: true,
                subtree: true
            }
        );

        if (document.fonts) {
            document.fonts.ready.then(scheduleLayout);
            document.fonts.addEventListener(
                "loadingdone", scheduleLayout
            );
        }

        scheduleLayout();
    }

    if (document.readyState === "loading") {
        document.addEventListener(
            "DOMContentLoaded", start, { once: true }
        );
    } else {
        start();
    }
})();
