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
        let busy = false;
        let disposed = false;
        let activeDialog = null;

        const requestLifetime = new AbortController();
        const recipeSlug = root.dataset.recipeSlug || "";

        const cropButton =
            get('[data-gallery-action="crop"]');

        function updateBusy(value) {
            busy = value;

            picker.disabled =
                busy || items.length >= max;

            selection.inert = busy;
            thumbs.inert = busy;

            root.setAttribute(
                "aria-busy",
                String(busy)
            );
        }

        async function openCrop(source, crop = null) {
            const dialog = document.querySelector(
                "[data-recipe-crop-dialog]"
            );

            if (!dialog || !window.EmmaRecipeCropDialog)
                throw new Error("Crop dialog unavailable");

            activeDialog = dialog;

            try {
                return await window.EmmaRecipeCropDialog.open(
                    dialog,
                    source,
                    crop
                );
            }
            finally {
                activeDialog = null;
            }
        }

        function releasePreview(item) {
            if (item.url.startsWith("blob:"))
                URL.revokeObjectURL(item.url);
        }

        function validCrop(crop) {
            return crop &&
                Number.isFinite(crop.centerX) &&
                Number.isFinite(crop.centerY) &&
                Number.isFinite(crop.zoom) &&
                crop.centerX >= 0 &&
                crop.centerX <= 1 &&
                crop.centerY >= 0 &&
                crop.centerY <= 1 &&
                crop.zoom >= 1 &&
                crop.zoom <= 4;
        }

        function sync() {
            manifest.value = JSON.stringify({
                version: root.dataset.version,
                images: items.map(({ id, key, imageAlt, crop }) => ({
                    id, key, imageAlt,
                    crop: crop || null
                }))
            });
        }

        function render() {
            thumbs.replaceChildren();
            count.textContent = `${items.length} af ${max} billeder`;
            picker.disabled = busy || items.length >= max;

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

        async function recropSelected() {
            if (!selected || busy || disposed) return;

            const item = selected;

            updateBusy(true);
            error.textContent = "";

            try {
                let source;
                let initialCrop = item.crop || null;

                if (item.input) {
                    source = item.input.files[0];
                }
                else {
                    if (!recipeSlug)
                        throw new Error("Missing recipe slug");

                    error.textContent = "Henter billede...";

                    const url =
                        "/admin/opskrift/" +
                        encodeURIComponent(recipeSlug) +
                        "/billeder/" +
                        encodeURIComponent(item.id) +
                        "/kilde";

                    const response = await fetch(url, {
                        method: "GET",
                        credentials: "same-origin",
                        cache: "no-store",
                        redirect: "error",
                        signal: requestLifetime.signal
                    });

                    if (response.status === 404) {
                        error.textContent =
                            "Det oprindelige billede er ikke gemt. " +
                            "Tilføj originalbilledet igen for at kunne beskære det.";
                        return;
                    }

                    if (!response.ok)
                        throw new Error("Source unavailable");

                    const type =
                        response.headers.get("Content-Type") || "";

                    if (type.split(";")[0].trim() !== "image/webp")
                        throw new Error("Invalid source type");

                    const names = [
                        "X-Crop-Center-X",
                        "X-Crop-Center-Y",
                        "X-Crop-Zoom"
                    ];

                    const values = names.map(name =>
                        response.headers.get(name));

                    if (values.some(value =>
                        value === null || !value.trim()))
                        throw new Error("Missing crop metadata");

                    const savedCrop = {
                        centerX: Number(values[0]),
                        centerY: Number(values[1]),
                        zoom: Number(values[2])
                    };

                    if (!validCrop(savedCrop))
                        throw new Error("Invalid crop metadata");

                    initialCrop = item.crop || savedCrop;

                    source = await response.blob();

                    if (!source.size ||
                        source.size > 200 * 1024 * 1024)
                        throw new Error("Invalid source size");
                }

                if (disposed || !root.isConnected) return;

                error.textContent = "";

                const result = await openCrop(
                    source,
                    initialCrop
                );

                if (disposed ||
                    !root.isConnected ||
                    !result)
                    return;

                if (!validCrop(result.crop))
                    throw new Error("Invalid crop");

                const nextUrl =
                    URL.createObjectURL(result.preview);

                releasePreview(item);

                item.url = nextUrl;
                item.crop = result.crop;

                render();
            }
            catch {
                if (!disposed) {
                    error.textContent =
                        "Billedet kunne ikke beskæres. Prøv igen.";
                }
            }
            finally {
                if (!disposed) {
                    updateBusy(false);
                    render();
                }
            }
        }

        picker.addEventListener("change", async () => {
            if (busy || disposed) return;

            const chosen = Array.from(
                picker.files || []
            );

            picker.value = "";

            if (!chosen.length) return;

            updateBusy(true);
            error.textContent = "";

            try {
                for (const file of chosen) {
                    if (disposed || !root.isConnected)
                        break;

                    if (items.length >= max) {
                        error.textContent =
                            `Du kan højst tilføje ${max} billeder.`;
                        break;
                    }

                    if (!file.size || file.size > maxBytes) {
                        error.textContent =
                            `Hvert billede må højst fylde ${maxBytes / 1024 / 1024} MB.`;
                        continue;
                    }

                    const result = await openCrop(file);

                    if (disposed || !root.isConnected)
                        break;

                    // Cancel leaves the image unadded.
                    if (!result) continue;

                    if (!validCrop(result.crop))
                        throw new Error("Invalid crop");

                    const key = crypto.randomUUID();

                    const input =
                        document.createElement("input");

                    input.type = "file";
                    input.name = "gallery-" + key;

                    const transfer = new DataTransfer();

                    // Retain the full original file,
                    // not the generated preview.
                    transfer.items.add(file);

                    input.files = transfer.files;

                    const url =
                        URL.createObjectURL(result.preview);

                    files.append(input);

                    selected = {
                        id: 0,
                        key,
                        imageAlt: "",
                        url,
                        input,
                        crop: result.crop
                    };

                    items.push(selected);

                    render();
                }
            }
            catch {
                if (!disposed) {
                    error.textContent =
                        "Billedet kunne ikke tilføjes. Prøv igen.";
                }
            }
            finally {
                if (!disposed) {
                    updateBusy(false);
                    render();
                }
            }
        });


        alt.addEventListener("input", () => {
            if (!selected) return;

            selected.imageAlt = alt.value;
            preview.alt = alt.value;
            sync();
        });

        root.querySelectorAll("[data-gallery-action]").forEach(button => {
            button.addEventListener("click", () => {
                if (!selected || busy || disposed) return;

                if (button === cropButton) {
                    void recropSelected();
                    return;
                }

                const index = items.indexOf(selected);

                if (button.dataset.galleryAction === "remove") {
                    if (selected.input)
                        selected.input.remove();

                    releasePreview(selected);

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
            if (busy) {
                event.preventDefault();
                event.stopImmediatePropagation();

                error.textContent =
                    "Afslut beskæringen, inden du gemmer opskriften.";

                return;
            }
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
            disposed = true;

            requestLifetime.abort();

            if (activeDialog) {
                window.EmmaRecipeCropDialog?.cancel(
                    activeDialog
                );
            }

            form.removeEventListener("submit", validate, true);

            items.forEach(releasePreview);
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
