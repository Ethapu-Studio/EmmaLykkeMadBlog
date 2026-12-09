(() => {
    const initialized = new WeakSet();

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

        const ctx = canvas.getContext('2d');
        const width = canvas.width;
        const height = canvas.height;

        let image = null;
        let objectUrl = null;
        let generation = 0;
        let zoom = 1;
        let x = 0;
        let y = 0;
        let drag = null;
        let saving = false;

        function message(text = '') {
            error.textContent = text;
            error.hidden = !text;
        }

        function releaseImage() {
            if (objectUrl) URL.revokeObjectURL(objectUrl);

            objectUrl = null;
            image = null;
            drag = null;
        }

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
                resetCrop();
                save.disabled = false;
            }
            catch {
                URL.revokeObjectURL(url);

                if (current === generation) {
                    message('Billedet kunne ikke åbnes. Vælg JPEG, PNG eller WebP.');
                }
            }
        });

        zoomInput.addEventListener('input', () => {
            if (!image || saving) return;

            const previous = zoom;

            zoom = Number(zoomInput.value);

            const ratio = zoom / previous;

            // Keep the centre of the crop stationary.
            x = width / 2 - (width / 2 - x) * ratio;
            y = height / 2 - (height / 2 - y) * ratio;

            draw();
        });

        reset.addEventListener('click', () => {
            if (!saving) resetCrop();
        });

        canvas.addEventListener('pointerdown', event => {
            if (!image || saving || drag) return;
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
            if (!image || saving) return;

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

        form.addEventListener('submit', async event => {
            event.preventDefault();

            if (!image || saving) return;

            saving = true;
            drag = null;

            save.disabled = true;
            picker.disabled = true;
            zoomInput.disabled = true;
            reset.disabled = true;
            save.textContent = 'Gemmer...';

            message();

            try {
                draw();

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