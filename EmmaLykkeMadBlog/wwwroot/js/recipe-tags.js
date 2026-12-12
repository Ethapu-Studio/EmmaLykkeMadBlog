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

    // The preview may use the photograph's full rendered width.
    // Always respect the visible viewport as well.

    function getCardPreviewWidth(trigger, viewportWidth) {
        const article = trigger.closest("article");
        const media = article?.querySelector(".media");

        const mediaWidth =
            media?.getBoundingClientRect().width || 0;

        const articleWidth =
            article?.getBoundingClientRect().width || 0;

        const availableWidth =
            mediaWidth > 0
                ? mediaWidth
                : articleWidth > 0
                    ? articleWidth
                    : viewportWidth;

        return Math.max(
            1,
            Math.floor(
                Math.min(availableWidth, viewportWidth)
            )
        );
    }

    function fitCardTags(panel) {
        const container = panel.querySelector(
            "[data-rt-preview-chips]"
        );

        const more = panel.querySelector("[data-rt-more]");

        if (!container || !more) return;

        const tags = Array.from(
            container.querySelectorAll("[data-rt-preview-tag]")
        );

        const expanded =
            panel.classList.contains("rt-expanded");

        const focusedElement = document.activeElement;

        if (expanded) {
            tags.forEach(tag => {
                tag.hidden = false;
            });

            more.hidden = false;
            more.textContent = "Vis færre";

            more.setAttribute(
                "aria-expanded",
                "true"
            );

            more.setAttribute(
                "aria-label",
                "Vis færre tags"
            );

            panel.style.width = "max-content";

            return;
        }

        more.setAttribute(
            "aria-expanded",
            "false"
        );

        function applyVisibleCount(count) {
            tags.forEach((tag, index) => {
                tag.hidden = index >= count;
            });

            const remaining = tags.length - count;

            more.hidden = remaining === 0;
            more.textContent = `+${remaining}`;

            more.setAttribute(
                "aria-label",
                `Vis ${remaining} flere tags`
            );
        }

        function fitsWithinTwoRows() {
            const bounds =
                container.getBoundingClientRect();

            const tops = [];

            const items = Array.from(container.children)
                .filter(item => !item.hidden);

            for (const item of items) {
                const rect =
                    item.getBoundingClientRect();

                // Do not count clipped or overflowing tags
                // as successfully fitted items.

                if (
                    rect.right > bounds.right + 1 ||
                    rect.left < bounds.left - 1 ||
                    item.scrollWidth > item.clientWidth + 1
                ) {
                    return false;
                }

                if (!tops.some(
                    existing =>
                        Math.abs(existing - rect.top) < 3
                )) {
                    tops.push(rect.top);
                }

                if (tops.length > 2) {
                    return false;
                }
            }

            return true;
        }

        // First try all assigned tags using natural sizing.
        // Small collections therefore remain compact.

        panel.style.width = "max-content";

        let visibleCount = tags.length;

        applyVisibleCount(visibleCount);

        if (fitsWithinTwoRows()) {
            return;
        }

        // Use the photograph's available width while finding
        // the greatest number of complete visible tags.

        panel.style.width = panel.style.maxWidth;

        while (visibleCount > 0) {
            visibleCount--;

            applyVisibleCount(visibleCount);

            if (fitsWithinTwoRows()) {
                break;
            }
        }

        // Shrink the finished collection naturally whenever
        // possible without introducing an additional row.

        panel.style.width = "max-content";

        if (!fitsWithinTwoRows()) {
            panel.style.width = panel.style.maxWidth;
        }

        // Responsive changes must not leave keyboard focus
        // on a tag that has become hidden.

        if (
            tags.includes(focusedElement) &&
            focusedElement.hidden &&
            !more.hidden
        ) {
            more.focus({ preventScroll: true });
        }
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

        const isCard =
            panel.classList.contains("rt-card-popover");

        const viewportWidth =
            Math.max(1, width - margin * 2);

        const availableWidth = isCard
            ? getCardPreviewWidth(trigger, viewportWidth)
            : viewportWidth;

        panel.style.maxWidth =
            `${availableWidth}px`;

        panel.style.maxHeight =
            `${Math.max(1, height - margin * 2)}px`;

        if (isCard) {
            fitCardTags(panel);
        }

        const anchor = trigger.getBoundingClientRect();
        const box = panel.getBoundingClientRect();

        let left = anchor.right - box.width;

        left = Math.max(
            leftEdge + margin,
            Math.min(left, rightEdge - box.width - margin)
        );

        if (isCard) {
            const media = trigger
                .closest("article")
                ?.querySelector(".media");

            if (media) {
                const mediaBox =
                    media.getBoundingClientRect();

                const minimumLeft = Math.max(
                    leftEdge + margin,
                    mediaBox.left
                );

                const maximumLeft = Math.min(
                    rightEdge - margin - box.width,
                    mediaBox.right - box.width
                );

                // Align within the photograph whenever possible,
                // without allowing the popup outside the viewport.

                if (maximumLeft >= minimumLeft) {
                    left = Math.max(
                        minimumLeft,
                        Math.min(left, maximumLeft)
                    );
                }
            }
        }

        let top = anchor.bottom + gap;
        let placement = "below";

        const above = anchor.top - box.height - gap;

        if (
            top + box.height > bottomEdge - margin &&
            above >= topEdge + margin
        ) {
            top = above;
            placement = "above";
        }

        top = Math.max(
            topEdge + margin,
            Math.min(top, bottomEdge - box.height - margin)
        );

        panel.style.left = `${Math.round(left)}px`;
        panel.style.top = `${Math.round(top)}px`;

        if (isCard) {
            panel.dataset.rtPlacement = placement;

            const anchorCenter =
                anchor.left + anchor.width / 2;

            const arrowPosition = Math.max(
                12,
                Math.min(
                    anchorCenter - left,
                    box.width - 12
                )
            );

            panel.style.setProperty(
                "--rt-arrow-x",
                `${Math.round(arrowPosition)}px`
            );
        }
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

        panel.classList.remove("rt-expanded");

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
        }, 220);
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

        const more = event.target.closest("[data-rt-more]");

        if (more) {
            const panel = more.closest(panelSelector);

            if (
                !panel ||
                !active ||
                active.panel !== panel
            ) {
                return;
            }

            event.preventDefault();

            cancelClose();

            // Keep the overlay open while the visitor
            // interacts with the complete tag collection.
            active.mode = "click";

            panel.classList.toggle("rt-expanded");

            position(active.trigger, panel);

            if (more.hidden) {
                active.trigger.focus({
                    preventScroll: true
                });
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
            return;
        }

        // The search filter contains native checkboxes.
        // Label activation can temporarily move browser focus.
        // Do not dismiss the filter during tag selection.
        if (
            active.panel.classList.contains(
                "rt-filter-popover"
            )
        ) {
            return;
        }

        // Preserve the existing recipe card behaviour.
        closeActive();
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
