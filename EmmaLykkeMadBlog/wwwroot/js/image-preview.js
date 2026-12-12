(function () {
    "use strict";

    const editors = new Map();
    const galleries = new Map();
    const galleryKeys = new WeakMap();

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
        const slides = Array.from(
            root.querySelectorAll("[data-gallery-slide]")
        );

        const dots = Array.from(
            root.querySelectorAll("[data-slide-index]")
        );

        if (slides.length < 2) {
            return () => {};
        }

        const motion = window.matchMedia(
            "(prefers-reduced-motion: reduce)"
        );

        const pauseButton = root.querySelector(
            '[data-slide-action="pause"]'
        );

        const status = root.querySelector(
            "[data-gallery-status]"
        );

        const transitionDuration = 250;
        const autoplayInterval = 3500;

        const listeners = new AbortController();
        const signal = listeners.signal;

        let index = 0;
        let requestedIndex = 0;
        let requestVersion = 0;

        let timer = null;
        let focusTimer = null;

        let paused = motion.matches;
        let hovered = root.matches(":hover");

        let disposed = false;
        let animations = [];
        let gesture = null;

        function normalize(value) {
            return (
                (value % slides.length) + slides.length
            ) % slides.length;
        }

        function updateDots() {
            dots.forEach((dot, i) => {
                if (i === index) {
                    dot.setAttribute(
                        "aria-current",
                        "true"
                    );
                } else {
                    dot.removeAttribute(
                        "aria-current"
                    );
                }
            });
        }

        function settle() {
            const previousAnimations = animations;

            animations = [];

            previousAnimations.forEach(animation => {
                animation.cancel();
            });

            slides.forEach((image, i) => {
                const current = i === index;

                image.hidden = !current;

                image.setAttribute(
                    "aria-hidden",
                    current ? "false" : "true"
                );

                image.style.zIndex = current
                    ? "1"
                    : "";
            });

            updateDots();
        }

        function clearTimer() {
            clearInterval(timer);
            timer = null;
        }

        function restart() {
            clearTimer();

            if (disposed || !root.isConnected) {
                return;
            }

            if (pauseButton) {
                pauseButton.dataset.paused =
                    paused ? "true" : "false";

                pauseButton.setAttribute(
                    "aria-label",
                    paused
                        ? "Start billedvisning"
                        : "Sæt billedvisning på pause"
                );
            }

            if (
                !paused &&
                !hovered &&
                !gesture &&
                !root.contains(document.activeElement) &&
                !document.hidden
            ) {
                timer = setInterval(() => {
                    show(
                        requestedIndex + 1,
                        1,
                        false
                    );
                }, autoplayInterval);
            }
        }

        // Load the neighbouring slides before they are needed.
        // Leave the first photograph's original priority intact.

        function prepareNeighbours() {
            if (disposed) return;

            const neighbours = new Set([
                normalize(index + 1),
                normalize(index - 1)
            ]);

            neighbours.forEach(i => {
                const image = slides[i];

                if (image && i !== index) {
                    image.loading = "eager";
                }
            });
        }

        async function waitForImage(image) {
            image.loading = "eager";

            if (
                image.complete &&
                image.naturalWidth > 0
            ) {
                return true;
            }

            try {
                await image.decode();

                return image.naturalWidth > 0;
            } catch {
                return (
                    image.complete &&
                    image.naturalWidth > 0
                );
            }
        }

        async function show(
            next,
            direction = 1,
            userInitiated = true
        ) {
            if (
                disposed ||
                !Number.isInteger(next)
            ) {
                return;
            }

            const target = normalize(next);
            const version = ++requestVersion;

            requestedIndex = target;

            if (target === index) {
                return;
            }

            const incoming = slides[target];

            // Keep the existing photograph visible until
            // the next photograph is ready.

            const ready = await waitForImage(incoming);

            if (
                disposed ||
                version !== requestVersion ||
                !root.isConnected
            ) {
                return;
            }

            if (!ready) {
                requestedIndex = index;

                if (userInitiated && status) {
                    status.textContent =
                        "Billedet kunne ikke vises.";
                }

                return;
            }

            // Finish any interrupted animation cleanly.
            // Rapid clicks never leave extra visible slides.

            settle();

            const outgoing = slides[index];

            index = target;

            incoming.hidden = false;

            incoming.setAttribute(
                "aria-hidden",
                "false"
            );

            outgoing.setAttribute(
                "aria-hidden",
                "true"
            );

            updateDots();

            if (userInitiated && status) {
                status.textContent =
                    `Billede ${index + 1} af ${slides.length}`;
            }

            if (
                motion.matches ||
                document.hidden ||
                typeof incoming.animate !== "function"
            ) {
                settle();
                prepareNeighbours();
                return;
            }

            outgoing.style.zIndex = "1";
            incoming.style.zIndex = "2";

            const offset = direction < 0
                ? -100
                : 100;

            const options = {
                duration: transitionDuration,
                easing: "cubic-bezier(.22,.61,.36,1)",
                fill: "both"
            };

            const exitAnimation = outgoing.animate(
                [
                    {
                        transform: "translateX(0%)"
                    },
                    {
                        transform:
                            `translateX(${-offset}%)`
                    }
                ],
                options
            );

            const enterAnimation = incoming.animate(
                [
                    {
                        transform:
                            `translateX(${offset}%)`
                    },
                    {
                        transform: "translateX(0%)"
                    }
                ],
                options
            );

            const currentAnimations = [
                exitAnimation,
                enterAnimation
            ];

            animations = currentAnimations;

            Promise.all(
                currentAnimations.map(
                    animation => animation.finished
                )
            ).then(() => {

                if (
                    disposed ||
                    animations !== currentAnimations
                ) {
                    return;
                }

                settle();
                prepareNeighbours();

            }).catch(() => {
                // Animation cancellation is expected when
                // the visitor navigates rapidly.
            });

            prepareNeighbours();
        }

        function navigate(direction) {
            show(
                requestedIndex + direction,
                direction,
                true
            );

            restart();
        }

        function clickHandler(event) {
            if (!(event.target instanceof Element)) {
                return;
            }

            const button = event.target.closest("button");

            if (
                !button ||
                !root.contains(button)
            ) {
                return;
            }

            switch (button.dataset.slideAction) {
                case "prev":
                    navigate(-1);
                    return;

                case "next":
                    navigate(1);
                    return;

                case "pause":
                    paused = !paused;
                    break;

                default:
                    if (
                        button.dataset.slideIndex !== undefined
                    ) {
                        const next = Number(
                            button.dataset.slideIndex
                        );

                        if (
                            Number.isInteger(next) &&
                            next >= 0 &&
                            next < slides.length
                        ) {
                            show(
                                next,
                                next < requestedIndex
                                    ? -1
                                    : 1,
                                true
                            );
                        }
                    }

                    break;
            }

            restart();
        }

        root.addEventListener(
            "click",
            clickHandler,
            { signal }
        );

        root.addEventListener(
            "keydown",
            event => {
                if (
                    event.key !== "ArrowLeft" &&
                    event.key !== "ArrowRight"
                ) {
                    return;
                }

                if (
                    event.altKey ||
                    event.ctrlKey ||
                    event.metaKey ||
                    event.shiftKey
                ) {
                    return;
                }

                event.preventDefault();

                navigate(
                    event.key === "ArrowLeft"
                        ? -1
                        : 1
                );
            },
            { signal }
        );

        // Suspend autoplay while the visitor is interacting.

        root.addEventListener(
            "mouseenter",
            () => {
                hovered = true;
                restart();
            },
            { signal }
        );

        root.addEventListener(
            "mouseleave",
            () => {
                hovered = false;
                restart();
            },
            { signal }
        );

        root.addEventListener(
            "focusin",
            restart,
            { signal }
        );

        root.addEventListener(
            "focusout",
            () => {
                clearTimeout(focusTimer);

                focusTimer = setTimeout(
                    restart,
                    0
                );
            },
            { signal }
        );

        // Mobile swipe navigation.
        // Vertical scrolling and pinch zoom remain available.

        root.addEventListener(
            "pointerdown",
            event => {
                if (
                    event.pointerType !== "touch" ||
                    !event.isPrimary
                ) {
                    return;
                }

                if (
                    event.target instanceof Element &&
                    event.target.closest("button")
                ) {
                    return;
                }

                gesture = {
                    id: event.pointerId,
                    x: event.clientX,
                    y: event.clientY,
                    started: performance.now()
                };

                clearTimer();

                try {
                    root.setPointerCapture(
                        event.pointerId
                    );
                } catch {
                    // Pointer capture is optional.
                }
            },
            { signal }
        );

        root.addEventListener(
            "pointerup",
            event => {
                if (
                    !gesture ||
                    gesture.id !== event.pointerId
                ) {
                    return;
                }

                const start = gesture;

                gesture = null;

                const dx = event.clientX - start.x;
                const dy = event.clientY - start.y;

                const elapsed =
                    performance.now() - start.started;

                const threshold = Math.max(
                    35,
                    Math.min(
                        65,
                        root.clientWidth * .12
                    )
                );

                if (
                    elapsed < 1000 &&
                    Math.abs(dx) >= threshold &&
                    Math.abs(dx) > Math.abs(dy) * 1.5
                ) {
                    navigate(dx < 0 ? 1 : -1);
                } else {
                    restart();
                }
            },
            { signal }
        );

        function cancelGesture() {
            if (!gesture) return;

            gesture = null;

            restart();
        }

        root.addEventListener(
            "pointercancel",
            cancelGesture,
            { signal }
        );

        root.addEventListener(
            "lostpointercapture",
            cancelGesture,
            { signal }
        );

        document.addEventListener(
            "visibilitychange",
            () => {
                if (document.hidden) {
                    settle();
                }

                restart();
            },
            { signal }
        );

        function motionChanged(event) {
            if (event.matches) {
                paused = true;
                settle();
            }

            restart();
        }

        motion.addEventListener(
            "change",
            motionChanged
        );

        settle();
        prepareNeighbours();
        restart();

        return () => {
            disposed = true;

            requestVersion++;

            clearTimer();
            clearTimeout(focusTimer);

            gesture = null;

            listeners.abort();

            motion.removeEventListener(
                "change",
                motionChanged
            );

            animations.forEach(
                animation => animation.cancel()
            );

            animations = [];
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
            if (
                !root.isConnected ||
                galleryKeys.get(root) !== root.dataset.galleryKey
            ) {
                cleanup();
                galleries.delete(root);
                galleryKeys.delete(root);
            }
        }

        document.querySelectorAll("[data-gallery-editor]").forEach(root => {
            if (!editors.has(root)) editors.set(root, initEditor(root));
        });

        document.querySelectorAll("[data-recipe-gallery]").forEach(root => {
            if (!galleries.has(root)) {
                galleryKeys.set(
                    root,
                    root.dataset.galleryKey
                );

                galleries.set(
                    root,
                    initGallery(root)
                );
            }
        });
    }

    function start() {
        initialize();

        // Also supports Blazor enhanced navigation.
        new MutationObserver(initialize).observe(document.body, {
            childList: true,
            subtree: true,
            attributes: true,
            attributeFilter: ["data-gallery-key"]
        });
    }

    if (document.readyState === "loading")
        document.addEventListener("DOMContentLoaded", start);
    else
        start();
})();
