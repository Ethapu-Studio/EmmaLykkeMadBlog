(function () {
    "use strict";

    const editors = new Map();
    const galleries = new Map();

    function initEditor(root) {
        const get = selector => root.querySelector(selector);
        const thumbs = get("[data-gallery-thumbs]");
        const selection = get("[data-gallery-selection]");
        const preview = get("[data-gallery-preview]");
        const alt = get("[data-gallery-alt]");
        const picker = get("[data-gallery-picker]");
        const files = get("[data-gallery-files]");
        const manifest = get("[name=GalleryManifest]");
        const error = get("[data-gallery-error]");
        const count = get("[data-gallery-count]");
        const form = root.closest("form");
        const max = Number(root.dataset.maxImages);
        const maxBytes = Number(root.dataset.maxBytes);

        let items = JSON.parse(root.dataset.images || "[]").map(image => ({
            id: image.id,
            key: "",
            imageAlt: image.imageAlt,
            url: "/media/" + image.imagePath,
            input: null
        }));

        let selected = items[0] || null;
        let dragged = null;

        function sync() {
            manifest.value = JSON.stringify({
                version: root.dataset.version,
                images: items.map(({ id, key, imageAlt }) => ({
                    id, key, imageAlt
                }))
            });
        }

        function render() {
            thumbs.replaceChildren();
            count.textContent = `${items.length} af ${max} billeder`;
            picker.disabled = items.length >= max;

            items.forEach((item, index) => {
                const button = document.createElement("button");
                button.type = "button";
                button.className = "rg-thumb";
                button.draggable = true;
                button.setAttribute("aria-pressed", String(item === selected));
                button.setAttribute("aria-label", `Vælg billede ${index + 1}`);

                const image = document.createElement("img");
                image.src = item.url;
                image.alt = item.imageAlt;
                image.draggable = false;

                const number = document.createElement("span");
                number.className = "rg-number";
                number.textContent = index === 0 ? "1 · Forside" : String(index + 1);

                button.append(image, number);
                thumbs.append(button);

                button.onclick = () => {
                    selected = item;
                    error.textContent = "";
                    render();
                };

                button.ondragstart = event => {
                    dragged = item;
                    event.dataTransfer.effectAllowed = "move";
                    event.dataTransfer.setData("text/plain", String(index));
                };

                button.ondragover = event => {
                    if (dragged) event.preventDefault();
                };

                button.ondrop = event => {
                    event.preventDefault();
                    if (!dragged || dragged === item) return;

                    const from = items.indexOf(dragged);
                    const to = items.indexOf(item);
                    if (from < 0 || to < 0) return;

                    items.splice(from, 1);
                    items.splice(to, 0, dragged);
                    selected = dragged;
                    dragged = null;
                    render();
                };

                button.ondragend = () => { dragged = null; };
            });

            selection.hidden = !selected;

            if (selected) {
                preview.src = selected.url;
                preview.alt = selected.imageAlt;
                alt.value = selected.imageAlt;

                const index = items.indexOf(selected);
                get('[data-gallery-action="left"]').disabled = index === 0;
                get('[data-gallery-action="right"]').disabled = index === items.length - 1;
            } else {
                preview.removeAttribute("src");
                alt.value = "";
            }

            sync();
        }

        picker.addEventListener("change", () => {
            error.textContent = "";

            for (const file of Array.from(picker.files || [])) {
                if (items.length >= max) {
                    error.textContent = "Du kan højst tilføje 10 billeder.";
                    break;
                }

                if (!file.size || file.size > maxBytes) {
                    error.textContent = `Hvert billede må højst fylde ${maxBytes / 1024 / 1024} MB.`;
                    continue;
                }

                const key = crypto.randomUUID();
                const input = document.createElement("input");

                input.type = "file";
                input.name = "gallery-" + key;

                const transfer = new DataTransfer();
                transfer.items.add(file);
                input.files = transfer.files;

                files.append(input);

                selected = {
                    id: 0,
                    key,
                    imageAlt: "",
                    url: URL.createObjectURL(file),
                    input
                };

                items.push(selected);
            }

            picker.value = "";
            render();
        });

        alt.addEventListener("input", () => {
            if (!selected) return;

            selected.imageAlt = alt.value;
            preview.alt = alt.value;
            sync();
        });

        root.querySelectorAll("[data-gallery-action]").forEach(button => {
            button.addEventListener("click", () => {
                if (!selected) return;

                const index = items.indexOf(selected);

                if (button.dataset.galleryAction === "remove") {
                    if (selected.input) {
                        selected.input.remove();
                        URL.revokeObjectURL(selected.url);
                    }

                    items.splice(index, 1);
                    selected = items[Math.min(index, items.length - 1)] || null;
                } else {
                    const target = index + (button.dataset.galleryAction === "left" ? -1 : 1);

                    if (target >= 0 && target < items.length) {
                        [items[index], items[target]] = [items[target], items[index]];
                    }
                }

                error.textContent = "";
                render();
            });
        });

        function validate(event) {
            const invalid = items.find(item =>
                !item.imageAlt.trim() || item.imageAlt.trim().length > 200);

            if (invalid) {
                event.preventDefault();
                event.stopImmediatePropagation();
                selected = invalid;
                render();
                error.textContent = "Alle billeder skal have en billedbeskrivelse.";
                alt.focus();
                return;
            }

            sync();
        }

        form.addEventListener("submit", validate, true);
        render();

        return () => {
            form.removeEventListener("submit", validate, true);
            items.forEach(item => {
                if (item.input) URL.revokeObjectURL(item.url);
            });
        };
    }

    function initGallery(root) {
        const slides = Array.from(root.querySelectorAll("[data-gallery-slide]"));
        const dots = Array.from(root.querySelectorAll("[data-slide-index]"));

        if (slides.length < 2) return () => {};

        const motion = window.matchMedia("(prefers-reduced-motion: reduce)");
        const pauseButton = root.querySelector('[data-slide-action="pause"]');

        let index = 0;
        let timer = null;
        let paused = motion.matches;
        let hovered = false;

        function show(next) {
            index = (next + slides.length) % slides.length;

            slides.forEach((image, i) => { image.hidden = i !== index; });

            dots.forEach((dot, i) => {
                if (i === index) dot.setAttribute("aria-current", "true");
                else dot.removeAttribute("aria-current");
            });
        }

        function restart() {
            clearInterval(timer);

            pauseButton.textContent = paused ? "▶" : "Ⅱ";
            pauseButton.setAttribute(
                "aria-label",
                paused ? "Start billedvisning" : "Sæt billedvisning på pause"
            );

            if (!paused && !hovered &&
                !root.contains(document.activeElement) &&
                !document.hidden) {
                timer = setInterval(() => show(index + 1), 5000);
            }
        }

        root.addEventListener("click", event => {
            const button = event.target.closest("button");
            if (!button || !root.contains(button)) return;

            switch (button.dataset.slideAction) {
                case "prev": show(index - 1); break;
                case "next": show(index + 1); break;
                case "pause": paused = !paused; break;
                default:
                    if (button.dataset.slideIndex !== undefined)
                        show(Number(button.dataset.slideIndex));
                    break;
            }

            restart();
        });

        root.addEventListener("keydown", event => {
            if (event.key === "ArrowLeft" || event.key === "ArrowRight") {
                event.preventDefault();
                show(index + (event.key === "ArrowLeft" ? -1 : 1));
                restart();
            }
        });

        root.addEventListener("mouseenter", () => {
            hovered = true;
            restart();
        });

        root.addEventListener("mouseleave", () => {
            hovered = false;
            restart();
        });

        root.addEventListener("focusin", restart);
        root.addEventListener("focusout", () => setTimeout(restart, 0));
        document.addEventListener("visibilitychange", restart);

        function motionChanged(event) {
            if (event.matches) paused = true;
            restart();
        }

        motion.addEventListener("change", motionChanged);

        show(0);
        restart();

        return () => {
            clearInterval(timer);
            document.removeEventListener("visibilitychange", restart);
            motion.removeEventListener("change", motionChanged);
        };
    }

    function initialize() {
        for (const [root, cleanup] of editors) {
            if (!root.isConnected) {
                cleanup();
                editors.delete(root);
            }
        }

        for (const [root, cleanup] of galleries) {
            if (!root.isConnected) {
                cleanup();
                galleries.delete(root);
            }
        }

        document.querySelectorAll("[data-gallery-editor]").forEach(root => {
            if (!editors.has(root)) editors.set(root, initEditor(root));
        });

        document.querySelectorAll("[data-recipe-gallery]").forEach(root => {
            if (!galleries.has(root)) galleries.set(root, initGallery(root));
        });
    }

    function start() {
        initialize();

        // Also supports Blazor enhanced navigation.
        new MutationObserver(initialize).observe(document.body, {
            childList: true,
            subtree: true
        });
    }

    if (document.readyState === "loading")
        document.addEventListener("DOMContentLoaded", start);
    else
        start();
})();