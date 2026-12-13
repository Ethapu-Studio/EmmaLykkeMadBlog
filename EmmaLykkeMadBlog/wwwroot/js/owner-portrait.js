(() => {
    const initialized = new WeakSet();

    // Shared by profile, recipe and future article images.
    // The original drawing and interaction logic is reused.
    function createImageCropper(
        canvas,
        zoomInput,
        reset,
        isLocked = () => false
    ) {
        const ctx = canvas.getContext('2d');
        let width = canvas.width;
        let height = canvas.height;

        let image = null;
        let zoom = 1;
        let x = 0;
        let y = 0;
        let drag = null;

        function dimensions() {
            const scale = Math.max(
                width / image.naturalWidth,
                height / image.naturalHeight
            ) * zoom;

            return {
                w: image.naturalWidth * scale,
                h: image.naturalHeight * scale
            };
        }

        function draw() {
            if (!image) return;

            const { w, h } = dimensions();

            // Never allow empty space around the picture.
            x = Math.min(0, Math.max(width - w, x));
            y = Math.min(0, Math.max(height - h, y));

            ctx.fillStyle = '#ffffff';
            ctx.fillRect(0, 0, width, height);

            ctx.imageSmoothingEnabled = true;
            ctx.imageSmoothingQuality = 'high';
            ctx.drawImage(image, x, y, w, h);
        }

        function resetCrop() {
            if (!image) return;

            zoom = 1;
            zoomInput.value = '1';

            const { w, h } = dimensions();

            x = (width - w) / 2;
            y = (height - h) / 2;

            draw();
        }

        zoomInput.addEventListener('input', () => {
            if (!image || isLocked()) return;

            const previous = zoom;

            zoom = Number(zoomInput.value);

            const ratio = zoom / previous;

            // Keep the centre of the crop stationary.
            x = width / 2 - (width / 2 - x) * ratio;
            y = height / 2 - (height / 2 - y) * ratio;

            draw();
        });

        reset.addEventListener('click', () => {
            if (!isLocked()) resetCrop();
        });

        canvas.addEventListener('pointerdown', event => {
            if (!image || isLocked() || drag) return;
            if (event.button !== 0) return;

            drag = {
                id: event.pointerId,
                startX: event.clientX,
                startY: event.clientY,
                x,
                y
            };

            canvas.setPointerCapture(event.pointerId);
        });

        canvas.addEventListener('pointermove', event => {
            if (!drag || drag.id !== event.pointerId) return;

            const bounds = canvas.getBoundingClientRect();

            x = drag.x +
                (event.clientX - drag.startX) * width / bounds.width;

            y = drag.y +
                (event.clientY - drag.startY) * height / bounds.height;

            draw();
        });

        function stopDrag() {
            const pointerId = drag?.id;

            drag = null;

            if (pointerId !== undefined &&
                canvas.hasPointerCapture(pointerId)) {

                canvas.releasePointerCapture(pointerId);
            }
        }

        function endDrag(event) {
            if (drag?.id === event.pointerId)
                drag = null;
        }

        canvas.addEventListener('pointerup', endDrag);
        canvas.addEventListener('pointercancel', endDrag);
        canvas.addEventListener('lostpointercapture', endDrag);

        canvas.addEventListener('keydown', event => {
            if (!image || isLocked()) return;

            const step = event.shiftKey ? 100 : 20;

            switch (event.key) {
                case 'ArrowLeft': x -= step; break;
                case 'ArrowRight': x += step; break;
                case 'ArrowUp': y -= step; break;
                case 'ArrowDown': y += step; break;
                default: return;
            }

            event.preventDefault();
            draw();
        });

        function setImage(candidate, crop = null) {
            stopDrag();
            image = candidate;

            resetCrop();

            if (crop) restoreCrop(crop);
        }

        function clear() {
            stopDrag();
            image = null;

            ctx.clearRect(0, 0, width, height);
        }

        function getCrop() {
            if (!image) return null;

            draw();

            const { w, h } = dimensions();

            return {
                centerX: (width / 2 - x) / w,
                centerY: (height / 2 - y) / h,
                zoom
            };
        }

        function restoreCrop(crop) {
            if (!image) return false;

            if (!Number.isFinite(crop.centerX) ||
                !Number.isFinite(crop.centerY) ||
                !Number.isFinite(crop.zoom) ||
                crop.centerX < 0 ||
                crop.centerX > 1 ||
                crop.centerY < 0 ||
                crop.centerY > 1 ||
                crop.zoom < 1 ||
                crop.zoom > 4) {
                return false;
            }

            zoom = crop.zoom;
            zoomInput.value = String(zoom);

            const { w, h } = dimensions();

            x = width / 2 - crop.centerX * w;
            y = height / 2 - crop.centerY * h;

            draw();

            return true;
        }

        // Changes the preview canvas dimensions while
        // retaining the current normalized focal point
        // and zoom whenever the new format permits it.
        //
        // These are preview dimensions, not arbitrary
        // server-side output dimensions. The backend
        // continues to enforce approved crop formats.
        function setOutputSize(
            nextWidth,
            nextHeight,
            preserveCrop = true
        ) {
            if (isLocked() ||
                !Number.isSafeInteger(nextWidth) ||
                !Number.isSafeInteger(nextHeight) ||
                nextWidth <= 0 ||
                nextHeight <= 0 ||
                nextWidth > 2048 ||
                nextHeight > 2048 ||
                nextWidth * nextHeight > 4194304) {

                return false;
            }

            stopDrag();

            if (width === nextWidth &&
                height === nextHeight) {

                if (image && !preserveCrop)
                    resetCrop();

                return true;
            }

            // Read coordinates using the previous
            // canvas geometry before changing it.
            const previousCrop =
                image && preserveCrop
                    ? getCrop()
                    : null;

            width = nextWidth;
            height = nextHeight;

            // Resizing clears the canvas and resets
            // its drawing context state. draw()
            // restores the existing rendering settings.
            canvas.width = width;
            canvas.height = height;

            if (!image)
                return true;

            if (previousCrop &&
                restoreCrop(previousCrop)) {

                return true;
            }

            resetCrop();

            return true;
        }

        function getOutputSize() {
            return { width, height };
        }

        return {
            setImage,
            clear,
            draw,
            getCrop,
            restoreCrop,
            resetCrop,
            stopDrag,
            setOutputSize,
            getOutputSize
        };
    }

    window.EmmaImageCropper = Object.freeze({
        create: createImageCropper
    });



    // Recipe dialogs use the exact same cropper as
    // the existing profile picture dialog.
    const cropDialogs = new WeakMap();

    function getCropDialog(dialog) {
        const existing = cropDialogs.get(dialog);

        if (existing)
            return existing;

        if (!(dialog instanceof HTMLDialogElement))
            throw new Error('Invalid crop dialog');

        const get = selector =>
            dialog.querySelector(selector);

        const canvas = get('[data-recipe-crop-canvas]');
        const controls = get('[data-recipe-crop-controls]');
        const zoom = get('[data-recipe-crop-zoom]');
        const reset = get('[data-recipe-crop-reset]');
        const save = get('[data-recipe-crop-save]');
        const error = get('[data-recipe-crop-error]');
        const frame = get('[data-crop-frame]');
        const contextLabel = get('[data-crop-context]');
        const selector = get('[data-crop-format-selector]');

        const formatButtons = Array.from(
            dialog.querySelectorAll('[data-crop-format]')
        );

        if (!canvas || !controls || !zoom ||
            !reset || !save || !error ||
            !frame || !contextLabel || !selector ||
            formatButtons.length !== 4) {

            throw new Error('Incomplete crop dialog');
        }

        const formats = new Map();

        for (const button of formatButtons) {
            const id = Number(button.dataset.cropFormat);
            const width = Number(button.dataset.width);
            const height = Number(button.dataset.height);

            if (![1, 2, 3, 4].includes(id) ||
                formats.has(id) ||
                !Number.isSafeInteger(width) ||
                !Number.isSafeInteger(height) ||
                width <= 0 ||
                height <= 0 ||
                width > 2048 ||
                height > 2048) {

                throw new Error('Invalid crop format specification');
            }

            formats.set(id, { width, height });
        }

        const originalWidth = canvas.width;
        const originalHeight = canvas.height;

        let pending = null;
        let objectUrl = null;
        let generation = 0;
        let loading = false;
        let selectedFormat = 1;
        let allowedFormats = [1];
        let legacyRecipe = false;
        let decodedImage = null;
        let previousFocus = null;
        let observer = null;

        const cropper = createImageCropper(
            canvas,
            zoom,
            reset,
            () => loading
        );

        function message(text = '') {
            error.textContent = text;
            error.hidden = !text;
        }

        function release() {
            cropper.clear();
            decodedImage = null;

            if (objectUrl) {
                URL.revokeObjectURL(objectUrl);
                objectUrl = null;
            }
        }

        function syncControls() {
            selector.hidden =
                allowedFormats.length <= 1;

            zoom.disabled = loading;
            reset.disabled = loading;

            save.disabled =
                loading || !decodedImage;

            for (const button of formatButtons) {
                const id = Number(
                    button.dataset.cropFormat
                );

                button.hidden =
                    !allowedFormats.includes(id);

                button.disabled = loading;

                button.setAttribute(
                    'aria-pressed',
                    String(id === selectedFormat)
                );
            }
        }

        function selectFormat(
            format,
            preserveCrop = true
        ) {
            if (loading ||
                !allowedFormats.includes(format)) {

                return false;
            }

            const dimensions = formats.get(format);

            if (!dimensions)
                return false;

            // Preserve the original recipe canvas size
            // for the existing gallery workflow.
            const width = legacyRecipe
                ? originalWidth
                : dimensions.width;

            const height = legacyRecipe
                ? originalHeight
                : dimensions.height;

            if (!cropper.setOutputSize(
                width,
                height,
                preserveCrop
            )) {
                return false;
            }

            selectedFormat = format;

            frame.style.setProperty(
                '--crop-image-ratio',
                `${width} / ${height}`
            );

            syncControls();

            return true;
        }

        function finish(result) {
            generation++;

            const current = pending;
            pending = null;

            observer?.disconnect();
            observer = null;

            loading = false;

            release();

            controls.hidden = true;
            save.disabled = true;

            message();

            const focusTarget = previousFocus;
            previousFocus = null;

            if (dialog.open)
                dialog.close();

            current?.resolve(result);

            if (focusTarget instanceof HTMLElement &&
                focusTarget.isConnected) {

                focusTarget.focus({
                    preventScroll: true
                });
            }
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

        async function open(blob, options = {}) {
            if (pending || dialog.open)
                throw new Error('Crop dialog already open');

            if (!dialog.isConnected)
                throw new Error('Crop dialog unavailable');

            if (!(blob instanceof Blob) ||
                !blob.size ||
                blob.size > 200 * 1024 * 1024) {

                throw new Error('Invalid image source');
            }

            const requested = options.allowedFormats;

            if (!Array.isArray(requested) ||
                !requested.length ||
                requested.some(id => !formats.has(id))) {

                throw new Error('Invalid crop format options');
            }

            const allowed = [...new Set(requested)];

            if (!allowed.includes(options.format)) {
                throw new Error('Invalid initial crop format');
            }

            if (options.crop != null &&
                !validCrop(options.crop)) {

                throw new Error('Invalid initial crop');
            }

            legacyRecipe = options.legacyRecipe === true;

            if (legacyRecipe &&
                (
                    allowed.length !== 1 ||
                    allowed[0] !== 1
                )) {

                throw new Error('Invalid recipe crop format');
            }

            allowedFormats = allowed;
            selectedFormat = options.format;

            contextLabel.textContent =
                typeof options.context === 'string'
                    ? options.context
                    : 'Billeder';

            save.textContent =
                legacyRecipe
                    ? 'Gem billede'
                    : 'Brug billede';

            loading = false;

            release();

            if (!selectFormat(
                selectedFormat,
                false
            )) {
                throw new Error('Crop format could not be selected');
            }

            const current = ++generation;

            previousFocus = document.activeElement;

            controls.hidden = true;
            loading = true;

            syncControls();

            message('Indl\u00e6ser billede...');

            dialog.showModal();

            const result = new Promise(resolve => {
                pending = { resolve };
            });

            // Enhanced navigation may remove the dialog
            // without dispatching a normal close event.
            observer = new MutationObserver(() => {
                if (!dialog.isConnected && pending)
                    finish(null);
            });

            observer.observe(
                document.documentElement,
                {
                    childList: true,
                    subtree: true
                }
            );

            try {
                objectUrl = URL.createObjectURL(blob);

                const candidate = new Image();
                candidate.src = objectUrl;

                await candidate.decode();

                if (current !== generation ||
                    !dialog.open ||
                    !dialog.isConnected) {

                    return result;
                }

                const pixels =
                    candidate.naturalWidth *
                    candidate.naturalHeight;

                const maxPixels = Number(
                    dialog.dataset.maxPixels
                );

                if (!Number.isSafeInteger(pixels) ||
                    pixels <= 0 ||
                    !Number.isFinite(maxPixels) ||
                    maxPixels <= 0 ||
                    pixels > maxPixels) {

                    throw new Error('Invalid resolution');
                }

                decodedImage = candidate;

                cropper.setImage(
                    candidate,
                    options.crop || null
                );

                controls.hidden = false;
                loading = false;

                syncControls();
                message();

                canvas.focus({
                    preventScroll: true
                });
            }
            catch {
                if (current === generation) {
                    release();

                    loading = false;
                    controls.hidden = true;

                    syncControls();

                    message(
                        'Billedet kunne ikke \u00e5bnes.'
                    );
                }
            }

            return result;
        }

        for (const button of formatButtons) {
            button.addEventListener('click', () => {
                if (!pending ||
                    loading ||
                    !decodedImage) {

                    return;
                }

                const format = Number(
                    button.dataset.cropFormat
                );

                if (!selectFormat(format)) {
                    message(
                        'Billedformatet kunne ikke \u00e6ndres.'
                    );

                    return;
                }

                message();
            });
        }

        save.addEventListener('click', async () => {
            if (!pending ||
                loading ||
                !decodedImage) {

                return;
            }

            cropper.stopDrag();

            const crop = cropper.getCrop();

            if (!validCrop(crop))
                return;

            const current = pending;
            const format = selectedFormat;
            const dimensions = formats.get(format);

            loading = true;
            syncControls();

            let thumbnail = null;

            try {
                thumbnail =
                    document.createElement('canvas');

                thumbnail.width = dimensions.width;
                thumbnail.height = dimensions.height;

                const context =
                    thumbnail.getContext('2d');

                if (!context)
                    throw new Error('Canvas unavailable');

                context.drawImage(
                    canvas,
                    0,
                    0,
                    thumbnail.width,
                    thumbnail.height
                );

                const preview = await new Promise(
                    resolve => {
                        thumbnail.toBlob(
                            resolve,
                            'image/jpeg',
                            0.9
                        );
                    }
                );

                if (pending !== current)
                    return;

                if (!preview)
                    throw new Error('Preview encoding failed');

                // Existing recipe consumers retain
                // their exact original return contract.
                finish(
                    legacyRecipe
                        ? { crop, preview }
                        : { crop, preview, format }
                );
            }
            catch {
                if (pending !== current)
                    return;

                loading = false;

                syncControls();

                message(
                    'Besk\u00e6ringen kunne ikke gemmes.'
                );
            }
            finally {
                if (thumbnail) {
                    thumbnail.width = 0;
                    thumbnail.height = 0;
                }
            }
        });

        dialog.querySelectorAll(
            '[data-recipe-crop-close]'
        ).forEach(button => {
            button.addEventListener('click', () => {
                finish(null);
            });
        });

        dialog.addEventListener('cancel', event => {
            event.preventDefault();

            finish(null);
        });

        dialog.addEventListener('close', () => {
            if (!dialog.open && pending)
                finish(null);
        });

        const adapter = Object.freeze({
            open,
            cancel: () => finish(null)
        });

        cropDialogs.set(dialog, adapter);

        return adapter;
    }

    // Universal interface for new image consumers.
    window.EmmaCropDialog = Object.freeze({
        open(dialog, blob, options) {
            return getCropDialog(dialog).open(
                blob,
                options
            );
        },

        cancel(dialog) {
            cropDialogs.get(dialog)?.cancel();
        }
    });

    // Compatibility interface for the existing recipe
    // gallery. Uses the exact same dialog adapter.
    window.EmmaRecipeCropDialog = Object.freeze({
        open(dialog, blob, initialCrop = null) {
            return getCropDialog(dialog).open(
                blob,
                {
                    allowedFormats: [1],
                    format: 1,
                    crop: initialCrop,
                    context: 'Opskriftsbilleder',
                    legacyRecipe: true
                }
            );
        },

        cancel(dialog) {
            cropDialogs.get(dialog)?.cancel();
        }
    });

    function initialize(dialog) {
        if (initialized.has(dialog)) return;

        initialized.add(dialog);

        const get = selector =>
            dialog.querySelector(selector);

        const form = get('[data-portrait-form]');
        const picker = get('[data-portrait-source]');
        const output = get('[data-portrait-output]');
        const canvas = get('[data-portrait-canvas]');
        const controls = get('[data-portrait-controls]');
        const zoomInput = get('[data-portrait-zoom]');
        const save = get('[data-portrait-save]');
        const reset = get('[data-portrait-reset]');
        const error = get('[data-portrait-error]');

        const centerX = get('[data-portrait-center-x]');
        const centerY = get('[data-portrait-center-y]');
        const cropZoom = get('[data-portrait-crop-zoom]');
        const revisionInput = get('[data-portrait-revision]');

        let image = null;
        let originalFile = null;
        let revision = null;
        let objectUrl = null;
        let generation = 0;
        let saving = false;
        let loading = false;
        let sourceRequest = null;

        const cropper = createImageCropper(
            canvas,
            zoomInput,
            reset,
            () => saving || loading
        );

        function message(text = '') {
            error.textContent = text;
            error.hidden = !text;
        }

        function releaseImage() {
            cropper.clear();

            if (objectUrl)
                URL.revokeObjectURL(objectUrl);

            objectUrl = null;
            image = null;
            originalFile = null;
            revision = null;

            output.value = '';

            centerX.value = '';
            centerY.value = '';
            cropZoom.value = '';
            revisionInput.value = '';
        }

        function beginLoad() {
            generation++;

            sourceRequest?.abort();
            sourceRequest = null;

            releaseImage();

            loading = true;
            controls.hidden = true;
            save.disabled = true;

            message();

            return generation;
        }

        function isCurrent(current) {
            return current === generation &&
                dialog.open &&
                dialog.isConnected;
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

        async function displayImage(
            source,
            initialCrop,
            current
        ) {
            if (!isCurrent(current)) return false;

            const url = URL.createObjectURL(source);

            let retained = false;

            try {
                const candidate = new Image();

                candidate.src = url;

                await candidate.decode();

                if (!isCurrent(current))
                    return false;

                const pixels =
                    candidate.naturalWidth *
                    candidate.naturalHeight;

                if (!pixels ||
                    pixels > Number(dialog.dataset.maxPixels)) {
                    message(
                        'Billedet har en for stor opløsning.'
                    );

                    return false;
                }

                image = candidate;
                objectUrl = url;

                controls.hidden = false;

                cropper.setImage(
                    candidate,
                    initialCrop
                );

                retained = true;
                save.disabled = false;

                return true;
            }
            finally {
                if (!retained)
                    URL.revokeObjectURL(url);
            }
        }

        // Load the full retained photograph when the
        // existing profile picture dialog opens.
        async function loadRetainedPortrait() {
            const current = beginLoad();

            const request = new AbortController();

            sourceRequest = request;

            const timeout = setTimeout(
                () => request.abort(),
                65000
            );

            message('Henter profilbillede...');

            try {
                const response = await fetch(
                    '/admin/profilbillede/kilde',
                    {
                        method: 'GET',
                        credentials: 'same-origin',
                        cache: 'no-store',
                        redirect: 'error',
                        signal: request.signal
                    }
                );

                if (!isCurrent(current)) return;

                if (response.status === 404) {
                    message(
                        'Vælg det oprindelige billede eller et nyt billede for at kunne beskære det.'
                    );

                    return;
                }

                if (!response.ok)
                    throw new Error('Source unavailable');

                const type =
                    response.headers.get('Content-Type') || '';

                if (type.split(';')[0].trim() !== 'image/webp')
                    throw new Error('Invalid source type');

                const headers = [
                    'X-Crop-Center-X',
                    'X-Crop-Center-Y',
                    'X-Crop-Zoom'
                ].map(name =>
                    response.headers.get(name));

                if (headers.some(value =>
                    value === null || !value.trim())) {
                    throw new Error('Missing crop metadata');
                }

                const savedCrop = {
                    centerX: Number(headers[0]),
                    centerY: Number(headers[1]),
                    zoom: Number(headers[2])
                };

                const savedRevision =
                    response.headers.get(
                        'X-Portrait-Revision'
                    );

                if (!validCrop(savedCrop) ||
                    !savedRevision ||
                    !/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(savedRevision) ||
                    savedRevision ===
                        '00000000-0000-0000-0000-000000000000') {
                    throw new Error('Invalid portrait metadata');
                }

                const maxBytes =
                    200 * 1024 * 1024;

                const length =
                    response.headers.get('Content-Length');

                if (length !== null &&
                    (!Number.isSafeInteger(Number(length)) ||
                     Number(length) <= 0 ||
                     Number(length) > maxBytes)) {
                    throw new Error('Invalid source size');
                }

                const source = await response.blob();

                if (!isCurrent(current)) return;

                if (!source.size ||
                    source.size > maxBytes ||
                    (length !== null &&
                     source.size !== Number(length))) {
                    throw new Error('Invalid source size');
                }

                const displayed =
                    await displayImage(
                        source,
                        savedCrop,
                        current
                    );

                if (!displayed ||
                    !isCurrent(current))
                    return;

                revision = savedRevision;

                message();
            }
            catch {
                if (isCurrent(current)) {
                    releaseImage();

                    controls.hidden = true;
                    save.disabled = true;

                    message(
                        'Profilbilledet kunne ikke hentes. Prøv igen, eller vælg et nyt billede.'
                    );
                }
            }
            finally {
                clearTimeout(timeout);

                if (sourceRequest === request)
                    sourceRequest = null;

                if (isCurrent(current))
                    loading = false;
            }
        }

        // Selecting a new photograph cancels any
        // outstanding source retrieval.
        picker.addEventListener('change', async () => {
            if (saving) return;

            const file = picker.files[0];

            if (!file) return;

            const current = beginLoad();

            try {
                if (!file.size ||
                    file.size > Number(dialog.dataset.maxBytes)) {
                    message(
                        'Billedfilen er for stor eller tom.'
                    );

                    return;
                }

                const displayed =
                    await displayImage(
                        file,
                        null,
                        current
                    );

                if (!displayed ||
                    !isCurrent(current))
                    return;

                originalFile = file;

                message();
            }
            catch {
                if (isCurrent(current)) {
                    releaseImage();

                    controls.hidden = true;
                    save.disabled = true;

                    message(
                        'Billedet kunne ikke åbnes. Vælg JPEG, PNG eller WebP.'
                    );
                }
            }
            finally {
                if (isCurrent(current))
                    loading = false;
            }
        });

        form.addEventListener('submit', event => {
            event.preventDefault();

            if (!image || saving || loading)
                return;

            if (!originalFile && !revision)
                return;

            cropper.stopDrag();

            const crop = cropper.getCrop();

            if (!validCrop(crop)) {
                message('Beskæringen er ugyldig.');
                return;
            }

            saving = true;

            save.disabled = true;
            picker.disabled = true;
            zoomInput.disabled = true;
            reset.disabled = true;

            save.textContent = 'Gemmer...';

            message();

            try {
                centerX.value = String(crop.centerX);
                centerY.value = String(crop.centerY);
                cropZoom.value = String(crop.zoom);

                if (originalFile) {
                    // Upload the complete photograph,
                    // not the already cropped canvas.
                    form.action =
                        '/admin/profilbillede';

                    form.enctype =
                        'multipart/form-data';

                    revisionInput.value = '';

                    const files = new DataTransfer();

                    files.items.add(originalFile);

                    output.disabled = false;
                    output.files = files.files;
                }
                else {
                    // Only coordinates and revision
                    // are submitted when recropping.
                    form.action =
                        '/admin/profilbillede/beskaer';

                    form.enctype =
                        'application/x-www-form-urlencoded';

                    revisionInput.value = revision;

                    output.value = '';
                    output.disabled = true;
                }

                // Preserve the existing antiforgery
                // token and normal POST workflow.
                HTMLFormElement.prototype.submit.call(form);
            }
            catch {
                saving = false;

                save.disabled = false;
                picker.disabled = false;
                zoomInput.disabled = false;
                reset.disabled = false;
                output.disabled = false;

                save.textContent = 'Gem billede';

                message(
                    'Billedet kunne ikke gemmes. Prøv igen.'
                );
            }
        });

        dialog.querySelectorAll('[data-portrait-close]')
            .forEach(button => {
                button.addEventListener('click', () => {
                    if (!saving)
                        dialog.close();
                });
            });

        dialog.addEventListener('cancel', event => {
            if (saving)
                event.preventDefault();
        });

        dialog.addEventListener('close', () => {
            if (dialog.open) return;

            generation++;

            sourceRequest?.abort();
            sourceRequest = null;

            releaseImage();

            form.reset();

            form.action =
                '/admin/profilbillede';

            form.enctype =
                'multipart/form-data';

            output.value = '';
            output.disabled = false;

            controls.hidden = true;

            saving = false;
            loading = false;

            save.disabled = true;
            picker.disabled = false;
            zoomInput.disabled = false;
            reset.disabled = false;

            save.textContent = 'Gem billede';

            message();
        });

        dialog.addEventListener(
            'emma:portrait-open',
            () => {
                void loadRetainedPortrait();
            }
        );
    }


    document.addEventListener('click', event => {
        const opener = event.target.closest('[data-portrait-open]');

        if (!opener) return;

        const dialog = document.querySelector('[data-portrait-dialog]');

        if (!dialog) return;

        event.preventDefault();

        initialize(dialog);

        const account = opener.closest('details.account');

        if (account) {
            account.querySelector('summary')?.focus();
            account.open = false;
        }

        if (!dialog.open) {
            dialog.showModal();

            dialog.dispatchEvent(
                new Event('emma:portrait-open')
            );
        }
    });
})();
