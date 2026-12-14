(() => {
    "use strict";

    const selector = ".home .category-list";

    let list = null;
    let observer = null;
    let frame = 0;
    let lastWidth = -1;

    function fit() {
        frame = 0;

        if (!list || !list.isConnected) return;

        const items = Array.from(list.children);
        if (!items.length) return;

        const width = list.clientWidth;
        if (width <= 0) return;

        const gap =
            parseFloat(getComputedStyle(list).columnGap) || 0;

        const focused = document.activeElement;

        list.classList.add("category-fit-measuring");

        let visible = 0;
        let used = 0;
        let rows = 1;
        const maxRows = window.matchMedia("(max-width: 560px)").matches ? 2 : 1;

        try {
            for (const item of items) {
                const itemWidth =
                    item.getBoundingClientRect().width;

                const required =
                    used + itemWidth + (visible ? gap : 0);

                // Allow a small rounding safety margin.
                if (used && required > width - 1) {
                    if (rows === maxRows) break;
                    rows++;
                    used = itemWidth;
                } else {
                    used = required;
                }
                visible++;
            }
        } finally {
            list.classList.remove("category-fit-measuring");
        }

        // Always retain at least the first category.
        visible = Math.max(1, visible);

        // Phones use a fixed grid: at most two rows of three.
        if (window.matchMedia("(max-width: 560px)").matches) {
            visible = Math.min(6, items.length);
        }

        items.forEach((item, index) => {
            item.hidden = index >= visible;
        });

        list.classList.add("category-fit-ready");

        // Avoid losing keyboard focus when resizing.
        if (items.slice(visible).some(
            item => item.contains(focused)
        )) {
            items[visible - 1]
                ?.querySelector("a")
                ?.focus({ preventScroll: true });
        }
    }

    function schedule() {
        if (!frame) {
            frame = requestAnimationFrame(fit);
        }
    }

    function initialize() {
        const next = document.querySelector(selector);

        if (next === list) {
            if (list) schedule();
            return;
        }

        observer?.disconnect();

        list = next;
        lastWidth = -1;

        if (!list) return;

        if ("ResizeObserver" in window) {
            observer = new ResizeObserver(() => {
                if (!list) return;

                const width = list.clientWidth;

                if (width !== lastWidth) {
                    lastWidth = width;
                    schedule();
                }
            });

            observer.observe(list);
        }

        schedule();
    }

    function start() {
        initialize();

        // Handle enhanced navigation and updated category content.
        new MutationObserver(initialize).observe(document.body, {
            childList: true,
            characterData: true,
            subtree: true
        });

        window.addEventListener("resize", schedule, {
            passive: true
        });

        if (document.fonts) {
            document.fonts.ready.then(schedule);

            document.fonts.addEventListener(
                "loadingdone", schedule
            );
        }
    }

    if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", start);
    } else {
        start();
    }
})();