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
        const width = canvas.width;
        const height = canvas.height;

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

        function endDrag(event) {
            if (drag?.id === event.pointerId) drag = null;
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
            image = candidate;
            drag = null;

            resetCrop();

            if (crop) restoreCrop(crop);
        }

        function clear() {
            image = null;
            drag = null;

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

        return {
            setImage,
            clear,
            draw,
            getCrop,
            restoreCrop,
            resetCrop,
            stopDrag: () => { drag = null; }
        };
    }

    window.EmmaImageCropper = Object.freeze({
        create: createImageCropper
    });



    // Recipe dialogs use the exact same cropper as
    // the existing profile picture dialog.
    const recipeCropDialogs = new WeakMap();

    function getRecipeCropDialog(dialog) {
        const existing = recipeCropDialogs.get(dialog);

        if (existing) return existing;

        const get = selector =>
            dialog.querySelector(selector);

        const canvas = get('[data-recipe-crop-canvas]');
        const controls = get('[data-recipe-crop-controls]');
        const zoom = get('[data-recipe-crop-zoom]');
        const reset = get('[data-recipe-crop-reset]');
        const save = get('[data-recipe-crop-save]');
        const error = get('[data-recipe-crop-error]');

        let pending = null;
        let objectUrl = null;
        let generation = 0;
        let loading = false;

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

            if (objectUrl) {
                URL.revokeObjectURL(objectUrl);
                objectUrl = null;
            }
        }

        function finish(result) {
            generation++;

            const current = pending;
            pending = null;

            loading = false;

            release();

            controls.hidden = true;
            save.disabled = true;

            message();

            if (dialog.open)
                dialog.close();

            current?.resolve(result);
        }

        async function open(blob, initialCrop = null) {
            if (pending || dialog.open)
                throw new Error('Crop dialog already open');

            if (!(blob instanceof Blob) || !blob.size)
                throw new Error('Invalid image source');

            const current = ++generation;

            loading = true;
            controls.hidden = true;
            save.disabled = true;

            message();

            dialog.showModal();

            const result = new Promise(resolve => {
                pending = { resolve };
            });

            const url = URL.createObjectURL(blob);
            objectUrl = url;

            const candidate = new Image();
            candidate.src = url;

            try {
                await candidate.decode();

                if (current !== generation ||
                    !dialog.open) {
                    return result;
                }

                const pixels =
                    candidate.naturalWidth *
                    candidate.naturalHeight;

                if (!pixels ||
                    pixels > Number(dialog.dataset.maxPixels)) {
                    throw new Error('Invalid resolution');
                }

                controls.hidden = false;

                cropper.setImage(
                    candidate,
                    initialCrop
                );

                loading = false;
                save.disabled = false;
            }
            catch {
                if (current === generation) {
                    release();

                    loading = false;

                    message(
                        'Billedet kunne ikke åbnes.'
                    );
                }
            }

            return result;
        }

        save.addEventListener('click', async () => {
            if (!pending || loading) return;

            cropper.stopDrag();

            const crop = cropper.getCrop();

            if (!crop) return;

            const current = pending;

            loading = true;
            save.disabled = true;

            try {
                // A small local preview only.
                // The full photograph is retained separately.
                const thumbnail = document.createElement('canvas');

                thumbnail.width = 640;
                thumbnail.height = 480;

                const context = thumbnail.getContext('2d');

                context.drawImage(
                    canvas,
                    0, 0,
                    thumbnail.width,
                    thumbnail.height
                );

                const preview = await new Promise(resolve => {
                    thumbnail.toBlob(
                        resolve,
                        'image/jpeg',
                        0.9
                    );
                });

                if (pending !== current) return;

                if (!preview)
                    throw new Error('Preview encoding failed');

                finish({ crop, preview });
            }
            catch {
                if (pending !== current) return;

                loading = false;
                save.disabled = false;

                message('Beskæringen kunne ikke gemmes.');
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

        recipeCropDialogs.set(dialog, adapter);

        return adapter;
    }

    window.EmmaRecipeCropDialog = Object.freeze({
        open(dialog, blob, initialCrop = null) {
            return getRecipeCropDialog(dialog)
                .open(blob, initialCrop);
        },

        cancel(dialog) {
            recipeCropDialogs.get(dialog)?.cancel();
        }
    });

    function initialize(dialog) {
        if (initialized.has(dialog)) return;

        initialized.add(dialog);

        const form = dialog.querySelector('[data-portrait-form]');
        const picker = dialog.querySelector('[data-portrait-source]');
        const output = dialog.querySelector('[data-portrait-output]');
        const canvas = dialog.querySelector('[data-portrait-canvas]');
        const controls = dialog.querySelector('[data-portrait-controls]');
        const zoomInput = dialog.querySelector('[data-portrait-zoom]');
        const save = dialog.querySelector('[data-portrait-save]');
        const reset = dialog.querySelector('[data-portrait-reset]');
        const error = dialog.querySelector('[data-portrait-error]');


        let image = null;
        let objectUrl = null;
        let generation = 0;
        let saving = false;

        const cropper = createImageCropper(
            canvas,
            zoomInput,
            reset,
            () => saving
        );

        function message(text = '') {
            error.textContent = text;
            error.hidden = !text;
        }

        function releaseImage() {
            if (objectUrl) URL.revokeObjectURL(objectUrl);

            objectUrl = null;
            image = null;
            cropper.clear();
        }

        picker.addEventListener('change', async () => {
            const current = ++generation;

            releaseImage();
            controls.hidden = true;
            save.disabled = true;
            message();

            const file = picker.files[0];

            if (!file) return;

            if (file.size > Number(dialog.dataset.maxBytes)) {
                message('Billedfilen er for stor.');
                return;
            }

            const url = URL.createObjectURL(file);
            const candidate = new Image();

            candidate.src = url;

            try {
                await candidate.decode();

                if (current !== generation || !dialog.open) {
                    URL.revokeObjectURL(url);
                    return;
                }

                if (!candidate.naturalWidth ||
                    !candidate.naturalHeight ||
                    candidate.naturalWidth * candidate.naturalHeight >
                        Number(dialog.dataset.maxPixels)) {

                    URL.revokeObjectURL(url);
                    message('Billedet har en for stor opløsning.');
                    return;
                }

                image = candidate;
                objectUrl = url;

                controls.hidden = false;
                cropper.setImage(candidate);
                save.disabled = false;
            }
            catch {
                URL.revokeObjectURL(url);

                if (current === generation) {
                    message('Billedet kunne ikke åbnes. Vælg JPEG, PNG eller WebP.');
                }
            }
        });

        form.addEventListener('submit', async event => {
            event.preventDefault();

            if (!image || saving) return;

            saving = true;
            cropper.stopDrag();

            save.disabled = true;
            picker.disabled = true;
            zoomInput.disabled = true;
            reset.disabled = true;
            save.textContent = 'Gemmer...';

            message();

            try {
                cropper.draw();

                // Send only the finished crop, not the original file.
                const blob = await new Promise(resolve => {
                    canvas.toBlob(resolve, 'image/jpeg', 0.94);
                });

                if (!blob) throw new Error('Encoding failed');

                const files = new DataTransfer();

                files.items.add(new File(
                    [blob],
                    'profilbillede.jpg',
                    { type: 'image/jpeg' }
                ));

                output.files = files.files;

                // Standard POST including the antiforgery token.
                HTMLFormElement.prototype.submit.call(form);
            }
            catch {
                saving = false;
                save.disabled = false;
                picker.disabled = false;
                zoomInput.disabled = false;
                reset.disabled = false;
                save.textContent = 'Gem billede';

                message('Billedet kunne ikke gemmes. Prøv igen.');
            }
        });

        dialog.querySelectorAll('[data-portrait-close]')
            .forEach(button => {
                button.addEventListener('click', () => {
                    if (!saving) dialog.close();
                });
            });

        dialog.addEventListener('cancel', event => {
            if (saving) event.preventDefault();
        });

        dialog.addEventListener('close', () => {
            generation++;

            releaseImage();

            form.reset();
            output.value = '';
            controls.hidden = true;

            saving = false;
            save.disabled = true;
            picker.disabled = false;
            zoomInput.disabled = false;
            reset.disabled = false;
            save.textContent = 'Gem billede';

            message();
        });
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

        if (!dialog.open) dialog.showModal();
    });
})();
