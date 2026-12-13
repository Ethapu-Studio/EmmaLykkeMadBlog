(() => {
    'use strict';

    const endpoint = '/admin/blog-data/images/sources';

    const sourceLimit = 200 * 1024 * 1024;
    const uploadLimit = 50 * 1024 * 1024;
    const previewLimit = 4 * 1024 * 1024;
    const maxPixels = 100000000;

    const supportedFormats = new Set([1, 2, 3, 4]);

    const supportedUploadTypes = new Set([
        'image/jpeg',
        'image/png',
        'image/webp'
    ]);

    let activeOperation = null;

    class BlogImageError extends Error {
        constructor(message, code = 'unavailable', status = 0) {
            super(message);
            this.name = 'BlogImageError';
            this.code = code;
            this.status = status;
        }
    }

    function validId(value) {
        return typeof value === 'string' &&
            /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(value) &&
            value.toLowerCase() !==
                '00000000-0000-0000-0000-000000000000';
    }

    function validSource(source) {
        return source &&
            validId(source.id) &&
            Number.isSafeInteger(source.width) &&
            Number.isSafeInteger(source.height) &&
            source.width > 0 &&
            source.height > 0 &&
            source.width <= 16383 &&
            source.height <= 16383 &&
            source.width * source.height <= maxPixels &&
            typeof source.createdAt === 'string' &&
            Number.isFinite(Date.parse(source.createdAt));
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

    function assertSourceId(id) {
        if (!validId(id)) {
            throw new BlogImageError(
                'Billedet kunne ikke identificeres.',
                'invalid_source'
            );
        }
    }

    function makeError(status, code) {
        const messages = {
            invalid_image:
                'V\u00e6lg et gyldigt JPEG-, PNG- eller WebP-billede.',

            invalid_crop:
                'Besk\u00e6ringen er ugyldig.',

            image_too_large:
                'Billedets opl\u00f8sning er for stor.',

            too_large:
                'Billedet m\u00e5 h\u00f8jst fylde 50 MB.',

            media_busy:
                'Der arbejdes allerede med et billede. Pr\u00f8v igen om lidt.',

            source_unavailable:
                'Billedet kunne ikke findes eller indl\u00e6ses.',

            denied:
                'Du har ikke adgang. Log ind igen.',

            upload_uncertain:
                'Upload kunne ikke bekr\u00e6ftes. Pr\u00f8v at v\u00e6lge billedet igen.'
        };

        if (status === 401 || status === 403)
            code = 'denied';
        else if (status === 404)
            code = 'source_unavailable';
        else if (status === 413)
            code = 'too_large';
        else if (status === 429)
            code = 'media_busy';

        return new BlogImageError(
            messages[code] ||
                'Billedet kunne ikke indl\u00e6ses. Pr\u00f8v igen.',
            code || 'unavailable',
            status
        );
    }

    function abortError() {
        return new DOMException(
            'Operation cancelled',
            'AbortError'
        );
    }

    // One timeout covers both response headers and
    // consumption of the complete response body.
    async function request(
        url,
        options,
        consume,
        signal = null,
        timeoutMs = 120000
    ) {
        const controller = new AbortController();

        if (signal?.aborted)
            throw abortError();

        const cancel = () => controller.abort();

        signal?.addEventListener(
            'abort',
            cancel,
            { once: true }
        );

        const timeout = setTimeout(
            cancel,
            timeoutMs
        );

        try {
            const response = await fetch(url, {
                ...options,
                credentials: 'same-origin',
                cache: 'no-store',
                redirect: 'error',
                signal: controller.signal
            });

            if (!response.ok) {
                let code = null;

                try {
                    const bytes = await readBounded(
                        response,
                        65536,
                        controller.signal
                    );

                    const data = JSON.parse(
                        new TextDecoder().decode(bytes)
                    );

                    if (typeof data?.code === 'string')
                        code = data.code;
                }
                catch {
                    // Do not display arbitrary server responses.
                }

                throw makeError(
                    response.status,
                    code
                );
            }

            return await consume(
                response,
                controller.signal
            );
        }
        finally {
            clearTimeout(timeout);

            signal?.removeEventListener(
                'abort',
                cancel
            );
        }
    }

    async function readBounded(
        response,
        maximum,
        signal
    ) {
        const header = response.headers.get(
            'Content-Length'
        );

        if (header !== null) {
            const length = Number(header);

            if (!Number.isSafeInteger(length) ||
                length < 0 ||
                length > maximum) {

                await response.body?.cancel();

                throw makeError(
                    503,
                    'source_unavailable'
                );
            }
        }

        if (!response.body) {
            throw makeError(
                503,
                'source_unavailable'
            );
        }

        const reader = response.body.getReader();

        const chunks = [];
        let total = 0;

        try {
            while (true) {
                if (signal?.aborted)
                    throw abortError();

                const { done, value } =
                    await reader.read();

                if (done)
                    break;

                total += value.byteLength;

                if (total > maximum) {
                    throw makeError(
                        503,
                        'source_unavailable'
                    );
                }

                chunks.push(value);
            }

            if (header !== null &&
                total !== Number(header)) {

                throw makeError(
                    503,
                    'source_unavailable'
                );
            }

            const result = new Uint8Array(total);

            let offset = 0;

            for (const chunk of chunks) {
                result.set(chunk, offset);
                offset += chunk.byteLength;
            }

            return result;
        }
        catch (error) {
            await reader.cancel().catch(() => {});

            throw error;
        }
        finally {
            reader.releaseLock();
        }
    }

    async function readJson(response, signal) {
        const contentType = (
            response.headers.get('Content-Type') || ''
        ).split(';')[0].trim().toLowerCase();

        if (contentType !== 'application/json') {
            throw makeError(503, 'unavailable');
        }

        const bytes = await readBounded(
            response,
            65536,
            signal
        );

        return JSON.parse(
            new TextDecoder().decode(bytes)
        );
    }

    async function readWebp(
        response,
        maximum,
        signal
    ) {
        const contentType = (
            response.headers.get('Content-Type') || ''
        ).split(';')[0].trim().toLowerCase();

        if (contentType !== 'image/webp') {
            throw makeError(
                503,
                'source_unavailable'
            );
        }

        const bytes = await readBounded(
            response,
            maximum,
            signal
        );

        if (bytes.length < 12 ||
            bytes[0] !== 82 ||
            bytes[1] !== 73 ||
            bytes[2] !== 70 ||
            bytes[3] !== 70 ||
            bytes[8] !== 87 ||
            bytes[9] !== 69 ||
            bytes[10] !== 66 ||
            bytes[11] !== 80) {

            throw makeError(
                503,
                'source_unavailable'
            );
        }

        const declaredLength =
            new DataView(
                bytes.buffer,
                bytes.byteOffset,
                bytes.byteLength
            ).getUint32(4, true) + 8;

        if (declaredLength !== bytes.length) {
            throw makeError(
                503,
                'source_unavailable'
            );
        }

        return new Blob(
            [bytes],
            { type: 'image/webp' }
        );
    }

    function validateUpload(file) {
        if (!(file instanceof Blob) ||
            file.size <= 0 ||
            (
                file.type &&
                !supportedUploadTypes.has(file.type)
            )) {

            throw makeError(
                400,
                'invalid_image'
            );
        }

        if (file.size > uploadLimit) {
            throw makeError(
                413,
                'too_large'
            );
        }
    }

    async function upload(
        file,
        antiforgery,
        signal = null
    ) {
        validateUpload(file);

        if (!antiforgery ||
            typeof antiforgery.header !== 'string' ||
            !antiforgery.header.trim() ||
            typeof antiforgery.token !== 'string' ||
            !antiforgery.token.trim()) {

            throw makeError(403, 'denied');
        }

        const headers = new Headers();

        headers.set(
            'Content-Type',
            'application/octet-stream'
        );

        headers.set(
            antiforgery.header,
            antiforgery.token
        );

        try {
            const source = await request(
                endpoint,
                {
                    method: 'POST',
                    headers,
                    body: file
                },
                readJson,
                signal,
                180000
            );

            if (!validSource(source)) {
                throw makeError(
                    503,
                    'upload_uncertain'
                );
            }

            return source;
        }
        catch (error) {
            // An interrupted upload may already have
            // registered its source on the backend.
            // Never retry an upload automatically.
            if (error instanceof BlogImageError &&
                error.status >= 400 &&
                error.status < 500) {

                throw error;
            }

            throw makeError(
                503,
                'upload_uncertain'
            );
        }
    }

    async function getSource(id, signal = null) {
        assertSourceId(id);

        return request(
            `${endpoint}/${encodeURIComponent(id)}`,
            { method: 'GET' },
            (response, cancellation) =>
                readWebp(
                    response,
                    sourceLimit,
                    cancellation
                ),
            signal
        );
    }

    async function getPreview(
        placement,
        signal = null
    ) {
        if (!placement ||
            !validId(placement.sourceImageId) ||
            !supportedFormats.has(placement.format) ||
            !validCrop(placement.crop)) {

            throw makeError(400, 'invalid_crop');
        }

        const query = new URLSearchParams({
            format: String(placement.format),
            centerX: String(placement.crop.centerX),
            centerY: String(placement.crop.centerY),
            zoom: String(placement.crop.zoom)
        });

        return request(
            `${endpoint}/${encodeURIComponent(placement.sourceImageId)}/preview?${query}`,
            { method: 'GET' },
            (response, cancellation) =>
                readWebp(
                    response,
                    previewLimit,
                    cancellation
                ),
            signal
        );
    }

    // One active interactive crop operation.
    // Uploading and cropping do not save the article.
    async function selectImage(options) {
        if (activeOperation) {
            throw makeError(429, 'media_busy');
        }

        if (!options ||
            !(options.dialog instanceof HTMLDialogElement) ||
            !options.dialog.isConnected ||
            !window.EmmaCropDialog) {

            throw new BlogImageError(
                'Billedbesk\u00e6ringen er ikke tilg\u00e6ngelig.'
            );
        }

        const formats = Array.isArray(
            options.allowedFormats
        )
            ? [...new Set(options.allowedFormats)]
            : [1, 2, 3, 4];

        const format = options.format ??
            formats[0];

        if (!formats.length ||
            formats.some(id =>
                !supportedFormats.has(id)) ||
            !formats.includes(format) ||
            (
                options.crop != null &&
                !validCrop(options.crop)
            )) {

            throw makeError(400, 'invalid_crop');
        }

        const uploading = options.file != null;

        if (uploading === (options.sourceId != null)) {
            throw new BlogImageError(
                'V\u00e6lg et billede.',
                'invalid_source'
            );
        }

        if (uploading)
            validateUpload(options.file);
        else
            assertSourceId(options.sourceId);

        const controller = new AbortController();

        const operation = {
            controller,
            dialog: options.dialog
        };

        activeOperation = operation;

        const externalSignal = options.signal;

        const cancel = () => {
            controller.abort();

            window.EmmaCropDialog?.cancel(
                operation.dialog
            );
        };

        externalSignal?.addEventListener(
            'abort',
            cancel,
            { once: true }
        );

        try {
            if (externalSignal?.aborted)
                return null;

            let id = options.sourceId;

            if (uploading) {
                const source = await upload(
                    options.file,
                    options.antiforgery,
                    controller.signal
                );

                id = source.id;
            }

            if (controller.signal.aborted)
                return null;

            // Always crop the sanitized and
            // orientation-corrected retained source.
            const original = await getSource(
                id,
                controller.signal
            );

            if (controller.signal.aborted ||
                !options.dialog.isConnected) {

                return null;
            }

            const result =
                await window.EmmaCropDialog.open(
                    options.dialog,
                    original,
                    {
                        allowedFormats: formats,
                        format,
                        crop: options.crop || null,
                        context: options.context ||
                            'Blogbilleder'
                    }
                );

            if (!result ||
                controller.signal.aborted) {

                return null;
            }

            if (!formats.includes(result.format) ||
                !validCrop(result.crop) ||
                !(result.preview instanceof Blob) ||
                !result.preview.size) {

                throw makeError(
                    400,
                    'invalid_crop'
                );
            }

            return {
                placement: {
                    sourceImageId: id,
                    format: result.format,
                    imageAlt: options.imageAlt || '',
                    caption: options.caption || null,
                    crop: {
                        centerX: result.crop.centerX,
                        centerY: result.crop.centerY,
                        zoom: result.crop.zoom
                    }
                },

                // Local preview, deliberately separate
                // from the serializable placement.
                preview: result.preview
            };
        }
        catch (error) {
            if (controller.signal.aborted &&
                error?.code !== 'upload_uncertain') {

                return null;
            }

            throw error;
        }
        finally {
            externalSignal?.removeEventListener(
                'abort',
                cancel
            );

            if (activeOperation === operation)
                activeOperation = null;
        }
    }

    function cancelSelection() {
        const operation = activeOperation;

        if (!operation)
            return;

        operation.controller.abort();

        window.EmmaCropDialog?.cancel(
            operation.dialog
        );
    }

    window.addEventListener(
        'pagehide',
        cancelSelection
    );

    window.EmmaBlogImages = Object.freeze({
        upload,
        getSource,
        getPreview,
        selectImage,
        cancelSelection,
        validCrop,
        validSource,
        validateUpload
    });
})();
