(() => {
    "use strict";

    if (window.EmmaBlogEditorLoaded)
        return;

    window.EmmaBlogEditorLoaded = true;

    const states = new WeakMap();

    const root = "/admin/blog-data/articles";

    function editor() {
        return document.querySelector(
            "[data-blog-editor]"
        );
    }

    function find(container, selector) {
        return container.querySelector(selector);
    }

    function stateFor(container) {
        let state = states.get(container);

        if (!state) {
            state = {
                id: Number(container.dataset.beId),
                dirty: false,
                busy: false,
                creationUncertain: false,
                saveUncertain: false,
                baseline: null,
                coverImage: null,
                imageBusy: false,
                imageController: null,
                imagePreviews: new Map(),
                imageQueue: Promise.resolve(),
                blocks: null,
                blockSeed: null,
                builderReady: false,
                builderFailed: false,
                pickerIndex: null,
                previewMode: false,
                previewDevice: "desktop"
            };

            states.set(container, state);
        }

        return state;
    }

    function status(container, value) {
        find(
            container,
            "[data-be-status-message]"
        ).textContent = value;
    }

    function error(container, value = "") {
        const node = find(
            container,
            "[data-be-error]"
        );

        node.textContent = value;
        node.hidden = !value;
    }

    function getAntiforgery(container) {
        const form = find(
            container,
            "[data-be-token]"
        );

        if (!form)
            return null;

        const header = form.dataset.beHeader;
        const field = form.dataset.beField;

        const token =
            new FormData(form).get(field || "");

        if (!header ||
            typeof token !== "string" ||
            !token) {
            return null;
        }

        return { header, token };
    }

    function readFields(container) {
        const categoryValue = find(
            container,
            "[data-be-category]"
        ).value;

        const categoryId =
            categoryValue === ""
                ? null
                : Number(categoryValue);

        if (categoryId !== null &&
            (!Number.isSafeInteger(categoryId) ||
             categoryId <= 0)) {

            throw new Error(
                "Den valgte kategori er ugyldig."
            );
        }

        return {
            title: find(
                container,
                "[data-be-title]"
            ).value.trim(),

            shortDescription: find(
                container,
                "[data-be-description]"
            ).value.trim(),

            categoryId,

            // Public metadata is derived from the
            // article title and short description.
            // No administrator-managed SEO fields.
            seoTitle: null,
            seoDescription: null
        };
    }

    const blockTypes = Object.freeze({
        1: "Tekst",
        2: "Overskrift",
        3: "Billede",
        4: "Tekst og billede",
        5: "Billedgalleri",
        6: "Opskrift",
        7: "Blogindl\u00e6g",
        8: "Fremh\u00e6vet tekst",
        9: "Tabel",
        10: "Kilder",
        11: "Skillelinje"
    });

    // Enable additional block types only when their
    // complete editing functionality is available.
    const availableBlockTypes = new Set([1, 2, 3, 4, 6, 7, 8, 9, 10, 11]);

    function builderElement(container) {
        return find(container, "[data-be-block-editor]");
    }

    function builderLimits(container) {
        const builder = builderElement(container);

        return {
            blocks: Number(builder.dataset.beMaxBlocks),
            images: Number(builder.dataset.beMaxImages),
            text: Number(builder.dataset.beMaxText),
            heading: Number(builder.dataset.beMaxHeading),
            paragraphs: Number(builder.dataset.beMaxParagraphs),
            runs: Number(builder.dataset.beMaxRuns),
            url: Number(builder.dataset.beMaxUrl),
            tableRows: Number(builder.dataset.beMaxTableRows),
            tableColumns: Number(builder.dataset.beMaxTableColumns),
            tableCell: Number(builder.dataset.beMaxTableCell),
            sources: Number(builder.dataset.beMaxSources),
            caption: Number(builder.dataset.beMaxCaption)
        };
    }

    function makeElement(tag, className, text) {
        const element = document.createElement(tag);

        if (className)
            element.className = className;

        if (text !== undefined)
            element.textContent = text;

        return element;
    }

    function blockIcon(kind) {
        const ns = "http://www.w3.org/2000/svg";
        const svg = document.createElementNS(ns, "svg");

        svg.setAttribute("viewBox", "0 0 24 24");
        svg.setAttribute("width", "19");
        svg.setAttribute("height", "19");
        svg.setAttribute("fill", "none");
        svg.setAttribute("stroke", "currentColor");
        svg.setAttribute("stroke-width", "1.6");
        svg.setAttribute("stroke-linecap", "round");
        svg.setAttribute("stroke-linejoin", "round");
        svg.setAttribute("aria-hidden", "true");

        const paths = {
            1: [
                "M4 5h16",
                "M4 10h16",
                "M4 15h12",
                "M4 20h9"
            ],
            2: [
                "M5 4v16",
                "M19 4v16",
                "M5 12h14"
            ],
            3: [
                "M3 4h18v16H3z",
                "M3 17l5-5 4 4 4-6 5 7",
                "M8 8h.01"
            ],
            4: [
                "M3 4h18v16H3z",
                "M12 4v16",
                "M5 8h4",
                "M5 11h4",
                "M5 14h4",
                "M14 16l2-4 3 4"
            ],
            5: [
                "M2 5h9v14H2z",
                "M13 5h9v14h-9z",
                "M3 16l3-4 4 4",
                "M14 16l3-4 4 4"
            ],
            6: [
                "M5 3v7",
                "M2 3v4a3 3 0 0 0 6 0V3",
                "M5 10v11",
                "M16 3c-3 3-4 6-4 9h4",
                "M16 3v18"
            ],
            7: [
                "M5 3h10l4 4v14H5z",
                "M15 3v5h4",
                "M8 12h8",
                "M8 16h8"
            ],
            8: [
                "M9 18h6",
                "M10 22h4",
                "M8 15a7 7 0 1 1 8 0l-1 3H9z"
            ],
            9: [
                "M3 4h18v16H3z",
                "M3 9h18",
                "M3 14h18",
                "M9 4v16",
                "M15 4v16"
            ],
            10: [
                "M12 5v16",
                "M12 5C8 2 4 3 2 4v15c4-2 7-1 10 2",
                "M12 5c4-3 8-2 10-1v15c-4-2-7-1-10 2"
            ],
            11: [
                "M4 12h16"
            ],
            grip: [
                "M9 5h.01",
                "M15 5h.01",
                "M9 12h.01",
                "M15 12h.01",
                "M9 19h.01",
                "M15 19h.01"
            ],
            up: [
                "M12 19V5",
                "M6 11l6-6 6 6"
            ],
            down: [
                "M12 5v14",
                "M6 13l6 6 6-6"
            ],
            copy: [
                "M8 8h12v12H8z",
                "M16 8V4H4v12h4"
            ],
            delete: [
                "M4 7h16",
                "M9 7V4h6v3",
                "M6 7l1 14h10l1-14",
                "M10 11v6",
                "M14 11v6"
            ]
        };

        for (const data of paths[kind] || paths[1]) {
            const path = document.createElementNS(ns, "path");
            path.setAttribute("d", data);
            svg.appendChild(path);
        }

        return svg;
    }

    function builderNotice(container, message) {
        find(
            container,
            "[data-be-builder-status]"
        ).textContent = message;
    }

    function markBlocksDirty(container, message) {
        const state = stateFor(container);

        state.dirty = true;

        status(
            container,
            "Ikke-gemte \u00e6ndringer"
        );

        if (message)
            builderNotice(container, message);
    }

    function newBlock(type) {
        if (!availableBlockTypes.has(type)) {
            throw new Error("Indholdstypen er ugyldig.");
        }

        return {
            type,

            content: {
                version: 1,
                heading: null,
                headingLevel: 2,
                paragraphs: [],
                imagePosition: 2,
                columnRatio: 1,
                imageWidth: 1,
                alignment: 1,
                table: type === 9
                    ? {
                        headers: ["", ""],
                        rows: [["", ""]],
                        caption: null
                    }
                    : null,

                sources: []
            },

            recipeId: null,
            referencedArticleId: null,
            images: []
        };
    }

    function isSupportedBlockShape(block) {
        return block &&
            Number.isInteger(block.type) &&
            Object.prototype.hasOwnProperty.call(
                blockTypes,
                block.type
            ) &&
            block.content &&
            block.content.version === 1 &&
            Array.isArray(block.content.paragraphs) &&
            Array.isArray(block.content.sources) &&
            Array.isArray(block.images);
    }

    // ---------- Structured rich-text editing ----------

    function plainRun(text = "") {
        return {
            text,
            bold: false,
            italic: false,
            link: null
        };
    }

    function emptyParagraph() {
        return {
            type: 1,
            alignment: 1,
            runs: []
        };
    }

    function safeTextLink(value, maximum) {
        if (typeof value !== "string" ||
            !value ||
            value.length > maximum ||
            /[\u0000-\u001f\u007f]/.test(value)) {
            return null;
        }

        try {
            const parsed = new URL(value);

            if (parsed.protocol !== "https:" ||
                parsed.username ||
                parsed.password ||
                !parsed.hostname) {
                return null;
            }

            return value;
        } catch {
            return null;
        }
    }

    function normalizedRuns(runs, maximum) {
        const result = [];

        for (const source of runs) {
            if (!source ||
                typeof source.text !== "string" ||
                !source.text.length) {
                continue;
            }

            const run = {
                text: source.text,
                bold: !!source.bold,
                italic: !!source.italic,
                link: source.link || null
            };

            let remaining = run.text;

            while (remaining.length) {
                const previous =
                    result[result.length - 1];

                if (previous &&
                    previous.bold === run.bold &&
                    previous.italic === run.italic &&
                    previous.link === run.link &&
                    previous.text.length < maximum) {

                    let take = Math.min(
                        maximum - previous.text.length,
                        remaining.length
                    );

                    // Avoid splitting a UTF-16 surrogate pair.
                    if (take < remaining.length &&
                        /[\uD800-\uDBFF]/.test(
                            remaining.charAt(take - 1)
                        ) &&
                        /[\uDC00-\uDFFF]/.test(
                            remaining.charAt(take)
                        )) {
                        take--;
                    }

                    if (take > 0) {
                        previous.text += remaining.slice(0, take);
                        remaining = remaining.slice(take);
                        continue;
                    }
                }

                let take = Math.min(
                    maximum,
                    remaining.length
                );

                if (take < remaining.length &&
                    /[\uD800-\uDBFF]/.test(
                        remaining.charAt(take - 1)
                    ) &&
                    /[\uDC00-\uDFFF]/.test(
                        remaining.charAt(take)
                    )) {
                    take--;
                }

                result.push({
                    ...run,
                    text: remaining.slice(0, take)
                });

                remaining = remaining.slice(take);
            }
        }

        return result;
    }

    function runsText(runs) {
        return runs.map(run => run.text || "").join("");
    }

    function sliceRuns(runs, start, end) {
        const result = [];
        let offset = 0;

        for (const run of runs) {
            const next = offset + run.text.length;

            const from = Math.max(start, offset);
            const to = Math.min(end, next);

            if (to > from) {
                result.push({
                    ...run,
                    text: run.text.slice(
                        from - offset,
                        to - offset
                    )
                });
            }

            offset = next;
        }

        return result;
    }

    function renderParagraphRuns(area, paragraph) {
        const fragment =
            document.createDocumentFragment();

        for (const run of paragraph.runs) {
            if (!run.text)
                continue;

            let node = document.createTextNode(run.text);

            if (run.bold ||
                run.italic ||
                run.link) {

                const span = makeElement(
                    "span",
                    "be-rich-run"
                );

                if (run.bold) {
                    span.dataset.beBold = "true";
                }

                if (run.italic) {
                    span.dataset.beItalic = "true";
                }

                if (run.link) {
                    span.dataset.beLink = run.link;
                }

                span.appendChild(node);
                node = span;
            }

            fragment.appendChild(node);
        }

        area.replaceChildren(fragment);
    }

    function readParagraphRuns(area, limits) {
        const runs = [];

        function walk(node, formatting) {
            if (node.nodeType === Node.TEXT_NODE) {
                if (node.nodeValue) {
                    runs.push({
                        ...formatting,
                        text: node.nodeValue
                    });
                }

                return;
            }

            if (!(node instanceof Element))
                return;

            // Never interpret stored HTML or script content.
            if (["SCRIPT", "STYLE", "IFRAME",
                 "OBJECT", "EMBED"].includes(node.tagName)) {
                return;
            }

            if (node.tagName === "BR") {
                // Browsers may leave a single empty BR as
                // a caret placeholder in editable elements.
                if (node !== area.lastChild ||
                    area.childNodes.length > 1) {
                    runs.push({
                        ...formatting,
                        text: "\n"
                    });
                }

                return;
            }

            const next = {
                bold:
                    formatting.bold ||
                    node.dataset.beBold === "true" ||
                    node.tagName === "B" ||
                    node.tagName === "STRONG",

                italic:
                    formatting.italic ||
                    node.dataset.beItalic === "true" ||
                    node.tagName === "I" ||
                    node.tagName === "EM",

                link:
                    safeTextLink(
                        node.dataset.beLink,
                        limits.url
                    ) || formatting.link
            };

            for (const child of node.childNodes)
                walk(child, next);
        }

        for (const child of area.childNodes) {
            walk(child, {
                bold: false,
                italic: false,
                link: null
            });
        }

        return normalizedRuns(runs, limits.text);
    }

    function selectionOffsets(area) {
        const selection = window.getSelection();

        if (!selection || selection.rangeCount !== 1)
            return null;

        const range = selection.getRangeAt(0);

        if (!area.contains(range.startContainer) ||
            !area.contains(range.endContainer)) {
            return null;
        }

        const before = document.createRange();

        before.selectNodeContents(area);

        before.setEnd(
            range.startContainer,
            range.startOffset
        );

        const start = before.toString().length;

        return {
            start,
            end: start + range.toString().length
        };
    }

    function restoreSelection(area, start, end = start) {
        area.focus({ preventScroll: true });

        const walker = document.createTreeWalker(
            area,
            NodeFilter.SHOW_TEXT
        );

        let offset = 0;
        let startPoint = null;
        let endPoint = null;
        let node;

        while ((node = walker.nextNode())) {
            const length = node.nodeValue.length;

            if (!startPoint && start <= offset + length) {
                startPoint = [
                    node,
                    Math.max(0, start - offset)
                ];
            }

            if (!endPoint && end <= offset + length) {
                endPoint = [
                    node,
                    Math.max(0, end - offset)
                ];
            }

            offset += length;
        }

        const range = document.createRange();

        if (!startPoint || !endPoint) {
            range.selectNodeContents(area);
            range.collapse(false);
        } else {
            range.setStart(
                startPoint[0],
                startPoint[1]
            );

            range.setEnd(
                endPoint[0],
                endPoint[1]
            );
        }

        const selection = window.getSelection();

        if (selection) {
            selection.removeAllRanges();
            selection.addRange(range);
        }
    }

    function createRichTextEditor(container, block, index) {
        const limits = builderLimits(container);
        const state = stateFor(container);

        const wrapper = makeElement(
            "div",
            "be-rich-editor"
        );

        const toolbar = makeElement(
            "div",
            "be-rich-toolbar"
        );

        toolbar.setAttribute("role", "group");

        toolbar.setAttribute(
            "aria-label",
            `Formatering af tekstblok ${index + 1}`
        );

        const paragraphsElement = makeElement(
            "div",
            "be-rich-paragraphs"
        );

        const feedback = makeElement(
            "p",
            "be-rich-feedback"
        );

        feedback.setAttribute("role", "status");
        feedback.setAttribute("aria-live", "polite");

        let active = 0;
        let rememberedSelection = null;

        const controls = new Map();

        function paragraphs() {
            return block.content.paragraphs;
        }

        function ensureParagraph() {
            if (paragraphs().length === 0)
                paragraphs().push(emptyParagraph());
        }

        function areaAt(position) {
            return paragraphsElement.querySelector(
                `[data-be-paragraph="${position}"]`
            );
        }

        function announce(message) {
            feedback.textContent = message;
        }

        function captureSelection() {
            const area = areaAt(active);

            if (!area)
                return;

            const current = selectionOffsets(area);

            if (current)
                rememberedSelection = current;
        }

        function syncParagraph(position, area) {
            if (state.busy)
                return;

            const paragraph = paragraphs()[position];

            if (!paragraph)
                return;

            paragraph.runs =
                readParagraphRuns(area, limits);

            if (paragraph.runs.length > limits.runs) {
                announce(
                    "Teksten indeholder for meget formatering. Fjern noget formatering, eller opdel teksten."
                );
            }

            markBlocksDirty(container);
        }

        function setActive(position) {
            if (active !== position) {
                active = position;
                rememberedSelection = null;
            }

            updateToolbar();
        }

        function updateToolbar() {
            const paragraph = paragraphs()[active];

            const pressed = {
                bullet: paragraph?.type === 2,
                numbered: paragraph?.type === 3,
                left: paragraph?.alignment === 1,
                center: paragraph?.alignment === 2,
                right: paragraph?.alignment === 3
            };

            for (const [command, button] of controls) {
                if (command in pressed) {
                    button.setAttribute(
                        "aria-pressed",
                        String(pressed[command])
                    );
                }
            }
        }

        function selectionForActive() {
            const area = areaAt(active);

            if (!area)
                return null;

            return selectionOffsets(area) ||
                rememberedSelection;
        }

        function changeFormatting(command) {
            if (state.busy)
                return;

            const paragraph = paragraphs()[active];
            const area = areaAt(active);

            if (!paragraph || !area)
                return;

            const selected = selectionForActive();

            if (!selected ||
                selected.start === selected.end) {
                announce(
                    "Mark\u00e9r den tekst, du vil formatere."
                );

                area.focus();
                return;
            }

            const length = runsText(
                paragraph.runs
            ).length;

            const start = Math.max(
                0,
                Math.min(selected.start, length)
            );

            const end = Math.max(
                start,
                Math.min(selected.end, length)
            );

            if (start === end)
                return;

            const before = sliceRuns(
                paragraph.runs, 0, start
            );

            const middle = sliceRuns(
                paragraph.runs, start, end
            );

            const after = sliceRuns(
                paragraph.runs, end, length
            );

            if (command === "bold") {
                const enabled =
                    !middle.every(run => run.bold);

                middle.forEach(run => {
                    run.bold = enabled;
                });
            } else if (command === "italic") {
                const enabled =
                    !middle.every(run => run.italic);

                middle.forEach(run => {
                    run.italic = enabled;
                });
            } else if (command === "clear") {
                middle.forEach(run => {
                    run.bold = false;
                    run.italic = false;
                    run.link = null;
                });
            } else if (command === "link") {
                const existing = middle.every(
                    run => run.link === middle[0]?.link
                ) ? middle[0]?.link : "";

                const entered = window.prompt(
                    "Inds\u00e6t link. Lad feltet v\u00e6re tomt for at fjerne linket.",
                    existing || "https://"
                );

                if (entered === null) {
                    restoreSelection(area, start, end);
                    return;
                }

                const value = entered.trim();

                const link = value
                    ? safeTextLink(value, limits.url)
                    : null;

                if (value && !link) {
                    announce(
                        "Indtast et gyldigt link, der begynder med https://."
                    );

                    restoreSelection(area, start, end);
                    return;
                }

                middle.forEach(run => {
                    run.link = link;
                });
            }

            const next = normalizedRuns(
                [...before, ...middle, ...after],
                limits.text
            );

            if (next.length > limits.runs) {
                announce(
                    "Der kan ikke tilf\u00f8jes mere formatering i dette afsnit."
                );

                restoreSelection(area, start, end);
                return;
            }

            paragraph.runs = next;

            renderParagraphRuns(area, paragraph);
            restoreSelection(area, start, end);

            rememberedSelection = { start, end };

            markBlocksDirty(container);
            announce("Formatering opdateret.");
        }

        function changeParagraph(command) {
            if (state.busy)
                return;

            const paragraph = paragraphs()[active];
            const area = areaAt(active);

            if (!paragraph || !area)
                return;

            const selected = selectionForActive();

            if (command === "bullet") {
                paragraph.type =
                    paragraph.type === 2 ? 1 : 2;
            } else if (command === "numbered") {
                paragraph.type =
                    paragraph.type === 3 ? 1 : 3;
            } else {
                const alignments = {
                    left: 1,
                    center: 2,
                    right: 3
                };

                paragraph.alignment =
                    alignments[command] || 1;
            }

            const position = active;

            renderParagraphs();

            const next = areaAt(position);

            if (next) {
                const length =
                    runsText(paragraph.runs).length;

                restoreSelection(
                    next,
                    selected?.start ?? length,
                    selected?.end ?? length
                );
            }

            markBlocksDirty(container);
        }

        function insertParagraph(position, atEnd = false) {
            if (state.busy)
                return;

            if (paragraphs().length >= limits.paragraphs) {
                announce(
                    "Tilf\u00f8j en ny tekstblok for at skrive videre."
                );

                return;
            }

            const paragraph = paragraphs()[position];

            if (!paragraph)
                return;

            const area = areaAt(position);
            const selection =
                area && selectionOffsets(area);

            const length =
                runsText(paragraph.runs).length;

            const start = atEnd
                ? length
                : selection?.start ?? length;

            const end = atEnd
                ? length
                : selection?.end ?? start;

            const before = sliceRuns(
                paragraph.runs, 0, start
            );

            const after = sliceRuns(
                paragraph.runs, end, length
            );

            const next = {
                type: paragraph.type,
                alignment: paragraph.alignment,
                runs: after
            };

            // Enter on an empty list item ends the list.
            if (paragraph.type !== 1 &&
                length === 0 &&
                !atEnd) {

                paragraph.type = 1;

                renderParagraphs();
                restoreSelection(areaAt(position), 0);
                markBlocksDirty(container);

                return;
            }

            paragraph.runs = before;

            paragraphs().splice(
                position + 1,
                0,
                next
            );

            active = position + 1;
            rememberedSelection = null;

            renderParagraphs();

            restoreSelection(areaAt(active), 0);
            markBlocksDirty(container);
        }

        function mergeWithPrevious(position) {
            if (state.busy || position <= 0)
                return;

            const current = paragraphs()[position];
            const previous = paragraphs()[position - 1];

            const offset =
                runsText(previous.runs).length;

            const combined = normalizedRuns(
                [...previous.runs, ...current.runs],
                limits.text
            );

            if (combined.length > limits.runs) {
                announce(
                    "Afsnittene kan ikke samles, fordi teksten er for lang eller har for meget formatering."
                );

                return;
            }

            previous.runs = combined;

            paragraphs().splice(position, 1);

            active = position - 1;
            rememberedSelection = null;

            renderParagraphs();

            restoreSelection(areaAt(active), offset);
            markBlocksDirty(container);
        }

        function insertPlainText(position, area, text) {
            if (state.busy)
                return;

            const paragraph = paragraphs()[position];

            const selected =
                selectionOffsets(area);

            if (!selected)
                return;

            const length =
                runsText(paragraph.runs).length;

            const before = sliceRuns(
                paragraph.runs,
                0,
                selected.start
            );

            const after = sliceRuns(
                paragraph.runs,
                selected.end,
                length
            );

            const cleaned = text
                .replace(/\r\n?/g, "\n")
                .replace(
                    /[\u0000-\u0008\u000b\u000c\u000e-\u001f\u007f]/g,
                    ""
                );

            const next = normalizedRuns(
                [
                    ...before,
                    plainRun(cleaned),
                    ...after
                ],
                limits.text
            );

            if (next.length > limits.runs) {
                announce(
                    "Teksten er for lang til dette afsnit."
                );

                return;
            }

            paragraph.runs = next;

            renderParagraphRuns(area, paragraph);

            restoreSelection(
                area,
                selected.start + cleaned.length
            );

            markBlocksDirty(container);
        }

        function renderParagraphs() {
            ensureParagraph();

            const fragment =
                document.createDocumentFragment();

            let numbered = 0;

            paragraphs().forEach((paragraph, position) => {
                const row = makeElement(
                    "div",
                    "be-rich-paragraph"
                );

                row.dataset.beParagraphType =
                    String(paragraph.type);

                if (paragraph.type === 3)
                    numbered++;
                else
                    numbered = 0;

                if (paragraph.type !== 1) {
                    const marker = makeElement(
                        "span",
                        "be-rich-list-marker",
                        paragraph.type === 2
                            ? "\u2022"
                            : `${numbered}.`
                    );

                    marker.setAttribute(
                        "aria-hidden",
                        "true"
                    );

                    row.appendChild(marker);
                }

                const area = makeElement(
                    "div",
                    "be-rich-area"
                );

                area.contentEditable =
                    state.busy ? "false" : "true";

                area.dataset.beRichInput = "";
                area.dataset.beBlockInput = "";

                area.dataset.beParagraph =
                    String(position);

                area.dataset.beAlignment =
                    String(paragraph.alignment);

                area.dataset.placeholder =
                    "Skriv din tekst...";

                area.setAttribute(
                    "role",
                    "textbox"
                );

                area.setAttribute(
                    "aria-multiline",
                    "true"
                );

                area.setAttribute(
                    "aria-label",
                    `Afsnit ${position + 1}`
                );

                area.spellcheck = true;
                area.lang = "da";

                renderParagraphRuns(area, paragraph);

                area.addEventListener("focus", () => {
                    setActive(position);
                    captureSelection();
                });

                for (const name of ["keyup", "pointerup"]) {
                    area.addEventListener(name, () => {
                        setActive(position);
                        captureSelection();
                    });
                }

                area.addEventListener("input", () => {
                    syncParagraph(position, area);
                    setActive(position);
                    captureSelection();
                });

                area.addEventListener("paste", event => {
                    event.preventDefault();

                    const text =
                        event.clipboardData?.getData(
                            "text/plain"
                        ) || "";

                    insertPlainText(
                        position,
                        area,
                        text
                    );
                });

                // Do not allow arbitrary rich HTML
                // or external content through dropping.
                area.addEventListener("drop", event => {
                    event.preventDefault();
                });

                area.addEventListener("beforeinput", event => {
                    if (state.busy) {
                        event.preventDefault();
                        return;
                    }

                    if (event.inputType === "insertParagraph" ||
                        event.inputType === "insertLineBreak") {

                        event.preventDefault();

                        if (event.inputType === "insertLineBreak") {
                            insertPlainText(
                                position, area, "\n"
                            );
                        } else {
                            insertParagraph(position);
                        }

                        return;
                    }

                    if (event.inputType.startsWith("format") ||
                        event.inputType === "insertFromDrop") {
                        event.preventDefault();
                    }
                });

                area.addEventListener("keydown", event => {
                    if (event.isComposing || state.busy)
                        return;

                    if (event.key === "Enter") {
                        event.preventDefault();

                        if (event.shiftKey) {
                            insertPlainText(
                                position, area, "\n"
                            );
                        } else {
                            insertParagraph(position);
                        }

                        return;
                    }

                    if (event.key === "Backspace") {
                        const selected =
                            selectionOffsets(area);

                        if (position > 0 &&
                            selected?.start === 0 &&
                            selected?.end === 0) {

                            event.preventDefault();

                            mergeWithPrevious(position);
                        }

                        return;
                    }

                    if ((event.ctrlKey || event.metaKey) &&
                        !event.altKey) {

                        const commands = {
                            b: "bold",
                            i: "italic",
                            k: "link"
                        };

                        const command =
                            commands[event.key.toLowerCase()];

                        if (command) {
                            event.preventDefault();

                            setActive(position);
                            captureSelection();

                            changeFormatting(command);
                        }
                    }
                });

                row.appendChild(area);
                fragment.appendChild(row);
            });

            paragraphsElement.replaceChildren(fragment);

            active = Math.min(
                active,
                paragraphs().length - 1
            );

            updateToolbar();
        }

        function addToolbarButton(
            command,
            label,
            symbol,
            paragraphCommand = false
        ) {
            const button = makeElement(
                "button",
                "be-rich-tool",
                symbol
            );

            button.type = "button";
            button.title = label;

            button.dataset.beRichCommand = command;

            button.setAttribute(
                "aria-label",
                label
            );

            // Keep the text selection when a toolbar
            // button is activated with a mouse.
            button.addEventListener("mousedown", event => {
                captureSelection();
                event.preventDefault();
            });

            button.addEventListener("click", () => {
                if (paragraphCommand)
                    changeParagraph(command);
                else
                    changeFormatting(command);
            });

            controls.set(command, button);
            toolbar.appendChild(button);
        }

        addToolbarButton(
            "bold", "Fed skrift", "B"
        );

        addToolbarButton(
            "italic", "Kursiv", "I"
        );

        addToolbarButton(
            "bullet", "Punktopstilling", "\u2022 \u2261", true
        );

        addToolbarButton(
            "numbered", "Nummereret liste", "1. \u2261", true
        );

        addToolbarButton(
            "link", "Inds\u00e6t eller fjern link", "Link"
        );

        addToolbarButton(
            "left", "Venstrestillet", "Venstre", true
        );

        addToolbarButton(
            "center", "Centreret", "Midt", true
        );

        addToolbarButton(
            "right", "H\u00f8jrestillet", "H\u00f8jre", true
        );

        addToolbarButton(
            "clear", "Fjern formatering", "Nulstil"
        );

        const addParagraph = makeElement(
            "button",
            "be-rich-add-paragraph",
            "+ Nyt afsnit"
        );

        addParagraph.type = "button";

        addParagraph.addEventListener("click", () => {
            insertParagraph(
                paragraphs().length - 1,
                true
            );
        });

        const help = makeElement(
            "p",
            "be-help",
            "Mark\u00e9r tekst for at formatere den. Tryk Enter for et nyt afsnit."
        );

        wrapper.append(
            toolbar,
            paragraphsElement,
            addParagraph,
            help,
            feedback
        );

        renderParagraphs();

        return wrapper;
    }

    function createHeadingEditor(container, block, index) {
        const wrapper = makeElement(
            "div",
            "be-heading-editor"
        );

        const level = makeElement(
            "select",
            "be-heading-level"
        );

        level.setAttribute(
            "aria-label",
            "Type af overskrift"
        );

        for (const [value, label] of [
            [2, "Overskrift"],
            [3, "Underoverskrift"]
        ]) {
            const option = makeElement(
                "option",
                "",
                label
            );

            option.value = String(value);

            level.appendChild(option);
        }

        level.value =
            String(block.content.headingLevel === 3 ? 3 : 2);

        const input = makeElement(
            "input",
            "be-block-heading"
        );

        input.type = "text";

        input.maxLength =
            builderLimits(container).heading;

        input.placeholder =
            "Skriv en overskrift...";

        input.value =
            block.content.heading || "";

        input.dataset.beBlockInput = "";

        input.dataset.beHeadingLevel = level.value;

        input.setAttribute(
            "aria-label",
            `Overskrift i indholdsblok ${index + 1}`
        );

        level.addEventListener("change", () => {
            if (stateFor(container).busy)
                return;

            block.content.headingLevel =
                Number(level.value);

            input.dataset.beHeadingLevel =
                level.value;
        });

        input.addEventListener("input", () => {
            if (!stateFor(container).busy) {
                block.content.heading = input.value;
            }
        });

        wrapper.append(level, input);

        return wrapper;
    }

    function preservedBlockSummary(block) {
        const parts = [];

        if (typeof block.content.heading === "string" &&
            block.content.heading.trim()) {
            parts.push(block.content.heading);
        }

        for (const paragraph of block.content.paragraphs) {
            if (!paragraph ||
                !Array.isArray(paragraph.runs))
                continue;

            const text = paragraph.runs
                .map(run =>
                    typeof run?.text === "string"
                        ? run.text
                        : "")
                .join("");

            if (text)
                parts.push(text);
        }

        if (block.images.length > 0) {
            parts.push(
                `${block.images.length} gemte billeder`
            );
        }

        if (block.recipeId)
            parts.push("Gemt opskriftshenvisning");

        if (block.referencedArticleId)
            parts.push("Gemt bloghenvisning");

        if (block.content.sources.length > 0) {
            parts.push(
                `${block.content.sources.length} gemte kilder`
            );
        }

        if (block.content.table)
            parts.push("Gemt tabel");

        const preview = parts.join("\n\n");

        return preview
            ? preview.slice(0, 1200) +
                (preview.length > 1200 ? "\u2026" : "") +
                "\n\nIndholdet bevares u\u00e6ndret."
            : "Indholdet bevares u\u00e6ndret.";
    }

    // ---------- Block ordering and duplication ----------

    function makeBlockControl(action, index, label, icon) {
        const button = makeElement(
            "button",
            "be-block-button"
        );

        button.type = "button";
        button.dataset.beBlockAction = action;
        button.dataset.beActionIndex = String(index);

        button.title = label;
        button.setAttribute("aria-label", label);
        button.appendChild(blockIcon(icon));

        return button;
    }

    function moveBlockToGap(container, from, gap) {
        const state = stateFor(container);

        if (state.busy ||
            !state.builderReady ||
            !Number.isInteger(from) ||
            from < 0 ||
            from >= state.blocks.length ||
            !Number.isInteger(gap) ||
            gap < 0 ||
            gap > state.blocks.length) {

            return null;
        }

        // A drop gap identifies the position before
        // removal of the original block.
        const destination =
            gap > from ? gap - 1 : gap;

        if (destination === from)
            return null;

        const [block] =
            state.blocks.splice(from, 1);

        state.blocks.splice(
            destination,
            0,
            block
        );

        state.pickerIndex = null;

        markBlocksDirty(
            container,
            `Indhold flyttet til plads ${destination + 1}.`
        );

        renderBlocks(container);

        return destination;
    }

    function duplicateBlock(container, index) {
        const state = stateFor(container);
        const limits = builderLimits(container);

        if (state.busy ||
            !state.builderReady ||
            !Number.isInteger(index) ||
            index < 0 ||
            index >= state.blocks.length) {

            return null;
        }

        if (state.blocks.length >= limits.blocks) {
            builderNotice(
                container,
                "Der kan ikke tilf\u00f8jes flere indholdsblokke."
            );

            return null;
        }

        const source = state.blocks[index];

        // Count image placements, not unique originals.
        // Reserve one placement for a possible cover image.
        const imageCount = state.blocks.reduce(
            (total, block) =>
                total + block.images.length,
            0
        );

        if (source.images.length > 0 &&
            (!Number.isSafeInteger(limits.images) ||
             imageCount + source.images.length + 1 >
                limits.images)) {

            builderNotice(
                container,
                "Der kan ikke tilf\u00f8jes flere billeder."
            );

            return null;
        }

        // The block contract contains only JSON data.
        // Deep copying prevents changes to one block
        // from affecting the other.
        const copy = JSON.parse(
            JSON.stringify(source)
        );

        const destination = index + 1;

        state.blocks.splice(
            destination,
            0,
            copy
        );

        state.pickerIndex = null;

        markBlocksDirty(
            container,
            "Indhold kopieret."
        );

        renderBlocks(container);

        return destination;
    }

    function syncBlockControls(container) {
        const state = stateFor(container);

        if (!state.builderReady ||
            !Array.isArray(state.blocks))
            return;

        const full =
            state.blocks.length >=
                builderLimits(container).blocks;

        for (const button of
            container.querySelectorAll(
                "[data-be-block-action]"
            )) {

            const index = Number(
                button.dataset.beActionIndex
            );

            const action =
                button.dataset.beBlockAction;

            button.disabled =
                state.busy ||
                (action === "up" && index === 0) ||
                (action === "down" &&
                    index === state.blocks.length - 1) ||
                (action === "copy" && full);
        }

        for (const handle of
            container.querySelectorAll(
                "[data-be-drag-handle]"
            )) {

            handle.draggable = !state.busy;
        }
    }

    function focusBlockAction(
        container,
        index,
        action
    ) {
        const row = find(
            container,
            `[data-be-block-index="${index}"]`
        );

        if (!row)
            return;

        const preferred = row.querySelector(
            `[data-be-block-action="${action}"]`
        );

        if (preferred && !preferred.disabled) {
            preferred.focus();
            return;
        }

        const fallback = row.querySelector(
            "[data-be-block-action]:not(:disabled)"
        );

        if (fallback) {
            fallback.focus();
        } else {
            focusBlock(container, index);
        }
    }

    // ---------- Image and text layout editing ----------

    function makeLayoutDiagram(position, ratio, imageOnly) {
        const diagram = makeElement(
            "span",
            "be-layout-diagram"
        );

        diagram.setAttribute("aria-hidden", "true");

        diagram.dataset.position = String(position);
        diagram.dataset.ratio = String(ratio);

        const image = makeElement(
            "span",
            "be-layout-diagram-image"
        );

        image.appendChild(blockIcon(3));

        if (imageOnly) {
            diagram.dataset.imageOnly = "true";

            if (ratio === 2) {
                image.classList.add(
                    "be-layout-diagram-centered"
                );
            }

            diagram.appendChild(image);

            return diagram;
        }

        const text = makeElement(
            "span",
            "be-layout-diagram-text"
        );

        for (let i = 0; i < 5; i++) {
            text.appendChild(
                makeElement(
                    "span",
                    "be-layout-diagram-line"
                )
            );
        }

        if (position === 1)
            diagram.append(image, text);
        else
            diagram.append(text, image);

        return diagram;
    }

    function createLayoutChoices(
        container,
        label,
        choices,
        current,
        onChange
    ) {
        const group = makeElement(
            "div",
            "be-layout-choice-group"
        );

        group.setAttribute("role", "group");
        group.setAttribute("aria-label", label);

        group.appendChild(
            makeElement(
                "p",
                "be-layout-label",
                label
            )
        );

        const options = makeElement(
            "div",
            "be-layout-choices"
        );

        options.dataset.count =
            String(choices.length);

        const buttons = [];

        for (const choice of choices) {
            const button = makeElement(
                "button",
                "be-layout-choice"
            );

            button.type = "button";
            button.dataset.beLayoutValue =
                String(choice.value);

            button.setAttribute(
                "aria-pressed",
                String(choice.value === current)
            );

            button.append(
                choice.diagram,
                makeElement(
                    "span",
                    "be-layout-choice-label",
                    choice.label
                )
            );

            button.addEventListener("click", () => {
                if (stateFor(container).busy)
                    return;

                if (button.getAttribute(
                    "aria-pressed"
                ) === "true") {
                    return;
                }

                onChange(choice.value);

                for (const item of buttons) {
                    item.setAttribute(
                        "aria-pressed",
                        String(item === button)
                    );
                }

                markBlocksDirty(
                    container,
                    "Layout opdateret."
                );
            });

            buttons.push(button);
            options.appendChild(button);
        }

        group.appendChild(options);

        return group;
    }

    // Only placeholders are rendered in this stage.
    // Stage 8.6 will replace this function with the
    // authenticated upload, image preview and crop UI.
    //
    // Never use SourceImageId as a public image URL.
    function imagePlacementValid(placement) {
        return placement &&
            typeof placement.sourceImageId === "string" &&
            /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i
                .test(placement.sourceImageId) &&
            placement.sourceImageId !==
                "00000000-0000-0000-0000-000000000000" &&
            [1, 2, 3, 4].includes(placement.format) &&
            window.EmmaBlogImages?.validCrop(
                placement.crop
            ) &&
            typeof placement.imageAlt === "string" &&
            (
                placement.caption == null ||
                typeof placement.caption === "string"
            );
    }

    function placementKey(placement) {
        return JSON.stringify([
            placement.sourceImageId,
            placement.format,
            placement.crop.centerX,
            placement.crop.centerY,
            placement.crop.zoom
        ]);
    }

    function allImagePlacements(state) {
        const placements = [];

        if (state.coverImage)
            placements.push(state.coverImage);

        for (const block of state.blocks || []) {
            for (const image of block.images || [])
                placements.push(image);
        }

        return placements;
    }

    function releaseUnusedImagePreviews(container) {
        const state = stateFor(container);

        const retained = new Set(
            allImagePlacements(state)
                .filter(imagePlacementValid)
                .map(placementKey)
        );

        for (const [key, entry] of state.imagePreviews) {
            if (!retained.has(key)) {
                if (entry.url)
                    URL.revokeObjectURL(entry.url);

                state.imagePreviews.delete(key);
            }
        }
    }

    function rememberImagePreview(
        container,
        placement,
        blob
    ) {
        const state = stateFor(container);
        const key = placementKey(placement);
        const existing = state.imagePreviews.get(key);

        if (existing?.url)
            URL.revokeObjectURL(existing.url);

        const entry = {
            url: URL.createObjectURL(blob),
            pending: null
        };

        state.imagePreviews.set(key, entry);

        return entry.url;
    }

    function queueImagePreview(
        container,
        placement
    ) {
        const state = stateFor(container);
        const key = placementKey(placement);

        const existing = state.imagePreviews.get(key);

        if (existing?.url)
            return Promise.resolve(existing.url);

        if (existing?.pending)
            return existing.pending;

        const entry = {
            url: null,
            pending: null
        };

        state.imagePreviews.set(key, entry);

        const work = async () => {
            if (!container.isConnected ||
                state.imagePreviews.get(key) !== entry ||
                state.imageBusy) {

                return null;
            }

            try {
                const blob =
                    await window.EmmaBlogImages.getPreview(
                        placement
                    );

                if (!container.isConnected ||
                    state.imagePreviews.get(key) !== entry) {

                    return null;
                }

                entry.url = URL.createObjectURL(blob);

                return entry.url;
            }
            catch {
                return null;
            }
        };

        entry.pending = state.imageQueue
            .catch(() => {})
            .then(work)
            .finally(() => {
                if (!entry.url &&
                    state.imagePreviews.get(key) === entry) {

                    state.imagePreviews.delete(key);
                }
            });

        state.imageQueue =
            entry.pending.catch(() => {});

        return entry.pending;
    }

    function createPlacementPicture(
        container,
        placement
    ) {
        const wrapper = makeElement(
            "div",
            "be-placement-picture"
        );

        const image = makeElement(
            "img",
            "be-placement-image"
        );

        image.alt = placement.imageAlt || "";
        image.decoding = "async";
        image.hidden = true;

        const notice = makeElement(
            "p",
            "be-help",
            "Indl\u00e6ser billede..."
        );

        const retry = makeElement(
            "button",
            "be-block-button",
            "Pr\u00f8v igen"
        );

        retry.type = "button";
        retry.hidden = true;

        wrapper.append(image, notice, retry);

        function display(url) {
            if (!url) {
                notice.textContent =
                    "Billedet kunne ikke indl\u00e6ses.";

                notice.hidden = false;
                retry.hidden = false;

                return;
            }

            image.src = url;
            image.hidden = false;
            notice.hidden = true;
            retry.hidden = true;
        }

        function load() {
            if (!container.isConnected)
                return;

            retry.hidden = true;
            notice.hidden = false;

            notice.textContent =
                "Indl\u00e6ser billede...";

            queueImagePreview(
                container,
                placement
            ).then(url => {
                if (wrapper.isConnected &&
                    container.isConnected) {

                    display(url);
                }
            });
        }

        image.addEventListener("error", () => {
            image.hidden = true;
            notice.hidden = false;
            retry.hidden = false;

            notice.textContent =
                "Billedet kunne ikke vises.";

            const state = stateFor(container);
            const key = placementKey(placement);
            const entry = state.imagePreviews.get(key);

            if (entry?.url === image.src) {
                URL.revokeObjectURL(entry.url);
                state.imagePreviews.delete(key);
            }
        });

        retry.addEventListener("click", load);

        const key = placementKey(placement);
        const cached =
            stateFor(container).imagePreviews.get(key);

        if (cached?.url)
            display(cached.url);
        else
            load();

        return wrapper;
    }

    function imageButton(text, handler) {
        const button = makeElement(
            "button",
            "be-block-button",
            text
        );

        button.type = "button";
        button.dataset.beImageControl = "";

        button.addEventListener("click", handler);

        return button;
    }

    function imageField(
        labelText,
        value,
        maximum,
        onChange,
        optional = false
    ) {
        const label = makeElement(
            "label",
            "be-image-field"
        );

        label.appendChild(
            makeElement(
                "span",
                "be-layout-label",
                labelText
            )
        );

        const input = makeElement(
            "textarea",
            "be-professional-input"
        );

        input.rows = 2;
        input.maxLength = maximum;
        input.value = value || "";
        input.dataset.beImageControl = "";

        input.addEventListener("input", () => {
            onChange(
                optional && !input.value.trim()
                    ? null
                    : input.value
            );
        });

        label.appendChild(input);

        return label;
    }

    function chooseLocalImage() {
        return new Promise(resolve => {
            const input = document.createElement("input");

            input.type = "file";
            input.accept =
                "image/jpeg,image/png,image/webp";

            input.addEventListener(
                "change",
                () => resolve(
                    input.files?.[0] || null
                ),
                { once: true }
            );

            input.addEventListener(
                "cancel",
                () => resolve(null),
                { once: true }
            );

            input.click();
        });
    }

    async function editImagePlacement(
        container,
        getPlacement,
        setPlacement,
        cover,
        recrop
    ) {
        const state = stateFor(container);

        if (state.busy ||
            state.imageBusy ||
            state.saveUncertain ||
            state.creationUncertain ||
            !window.EmmaBlogImages) {

            return;
        }

        const previous = getPlacement();

        if (!recrop &&
            !previous &&
            allImagePlacements(state).length >=
                builderLimits(container).images) {

            builderNotice(
                container,
                "Blogindl\u00e6gget kan ikke indeholde flere billeder."
            );

            return;
        }

        const dialog = find(
            container,
            "[data-universal-crop-dialog]"
        );

        if (!dialog) {
            builderNotice(
                container,
                "Billedbesk\u00e6ringen er ikke tilg\u00e6ngelig."
            );

            return;
        }

        let file = null;

        if (!recrop) {
            file = await chooseLocalImage();

            if (!file)
                return;
        }

        if (!container.isConnected ||
            state.busy ||
            state.imageBusy ||
            state.saveUncertain ||
            state.creationUncertain ||
            getPlacement() !== previous) {

            return;
        }

        if (recrop && !imagePlacementValid(previous))
            return;

        state.imageBusy = true;

        const controller = new AbortController();
        state.imageController = controller;

        let observer = null;

        const cancel = () => controller.abort();

        const form = find(
            container,
            "[data-be-form]"
        );

        try {
            observer = new MutationObserver(() => {
                if (!container.isConnected)
                    cancel();
            });

            observer.observe(
                document.documentElement,
                { childList: true, subtree: true }
            );

            window.addEventListener(
                "pagehide",
                cancel,
                { once: true }
            );

            form.inert = true;

            error(container);

            status(
                container,
                "Indl\u00e6ser billede..."
            );

            // Complete the current private preview
            // transfer before starting another operation.
            await state.imageQueue.catch(() => {});

            if (controller.signal.aborted)
                return;

            const allowedFormats = cover
                ? [1, 2]
                : [1, 2, 3, 4];

            const format =
                allowedFormats.includes(previous?.format)
                    ? previous.format
                    : cover ? 2 : 1;

            const result =
                await window.EmmaBlogImages.selectImage({
                    dialog,
                    file: recrop ? null : file,

                    sourceId: recrop
                        ? previous.sourceImageId
                        : null,

                    antiforgery:
                        getAntiforgery(container),

                    allowedFormats,
                    format,

                    crop: recrop
                        ? previous.crop
                        : null,

                    imageAlt: recrop
                        ? previous.imageAlt
                        : "",

                    caption: recrop
                        ? previous.caption
                        : null,

                    context: cover
                        ? "Forsidebillede"
                        : "Blogbilleder",

                    signal: controller.signal
                });

            if (!result ||
                !container.isConnected ||
                controller.signal.aborted ||
                getPlacement() !== previous) {

                return;
            }

            if (!imagePlacementValid(result.placement)) {
                throw new Error(
                    "Billedet kunne ikke gemmes i editoren."
                );
            }

            rememberImagePreview(
                container,
                result.placement,
                result.preview
            );

            setPlacement(result.placement);

            markBlocksDirty(
                container,
                "Billedet er opdateret."
            );
        }
        catch (failure) {
            if (container.isConnected) {
                error(
                    container,
                    failure?.message ||
                        "Billedet kunne ikke indl\u00e6ses."
                );
            }
        }
        finally {
            observer?.disconnect();

            window.removeEventListener(
                "pagehide",
                cancel
            );

            state.imageBusy = false;
            state.imageController = null;

            if (container.isConnected) {
                form.inert = false;

                releaseUnusedImagePreviews(container);

                renderCoverImage(container);
                renderBlocks(container);

                status(
                    container,
                    state.dirty
                        ? "Ikke-gemte \u00e6ndringer"
                        : ""
                );

                syncPublication(container);
            }
        }
    }

    function createImagePlacementEditor(
        container,
        getPlacement,
        setPlacement,
        cover = false
    ) {
        const state = stateFor(container);
        const placement = getPlacement();

        const slot = makeElement(
            "div",
            "be-image-slot"
        );

        slot.dataset.beImageFormat =
            String(placement?.format || (cover ? 2 : 1));

        if (placement &&
            imagePlacementValid(placement)) {

            slot.appendChild(
                createPlacementPicture(
                    container,
                    placement
                )
            );
        } else {
            const placeholder = makeElement(
                "div",
                "be-image-placeholder"
            );

            placeholder.append(
                blockIcon(3),
                makeElement(
                    "strong",
                    "be-image-placeholder-title",
                    cover
                        ? "Tilf\u00f8j forsidebillede"
                        : "Tilf\u00f8j billede"
                )
            );

            slot.appendChild(placeholder);
        }

        const actions = makeElement(
            "div",
            "be-image-actions"
        );

        actions.appendChild(
            imageButton(
                placement
                    ? "Skift billede"
                    : "Upload billede",
                () => editImagePlacement(
                    container,
                    getPlacement,
                    setPlacement,
                    cover,
                    false
                )
            )
        );

        if (placement) {
            actions.append(
                imageButton(
                    "Besk\u00e6r igen",
                    () => editImagePlacement(
                        container,
                        getPlacement,
                        setPlacement,
                        cover,
                        true
                    )
                ),

                imageButton(
                    "Fjern billede",
                    () => {
                        if (state.busy ||
                            state.imageBusy ||
                            state.saveUncertain ||
                            state.creationUncertain) {

                            return;
                        }

                        if (!window.confirm(
                            "Vil du fjerne billedet fra denne placering?"
                        )) {
                            return;
                        }

                        setPlacement(null);

                        markBlocksDirty(
                            container,
                            "Billedet er fjernet."
                        );

                        releaseUnusedImagePreviews(
                            container
                        );

                        renderCoverImage(container);
                        renderBlocks(container);
                    }
                )
            );
        }

        slot.appendChild(actions);

        if (placement) {
            const coverEditor = find(
                container,
                "[data-be-cover-editor]"
            );

            const maxAlt = Number(
                coverEditor.dataset.beMaxAlt
            );

            const maxCaption = Number(
                coverEditor.dataset.beMaxCaption
            );

            slot.append(
                imageField(
                    "Billedbeskrivelse",
                    placement.imageAlt,
                    maxAlt,
                    value => {
                        placement.imageAlt = value;

                        const image = slot.querySelector(
                            ".be-placement-image"
                        );

                        if (image)
                            image.alt = value;

                        markBlocksDirty(container);
                    }
                ),

                imageField(
                    "Billedtekst (valgfri)",
                    placement.caption,
                    maxCaption,
                    value => {
                        placement.caption = value;

                        markBlocksDirty(container);
                    },
                    true
                )
            );
        }

        return slot;
    }

    function renderCoverImage(container) {
        const state = stateFor(container);

        const target = find(
            container,
            "[data-be-cover-editor]"
        );

        if (!target)
            return;

        target.replaceChildren(
            createImagePlacementEditor(
                container,
                () => state.coverImage,
                value => {
                    state.coverImage = value;
                },
                true
            )
        );
    }

    function createImageSlot(
        container,
        block,
        position
    ) {
        const slot = createImagePlacementEditor(
            container,
            () => block.images[position] || null,
            value => {
                if (value === null) {
                    if (position < block.images.length)
                        block.images.splice(position, 1);

                    return;
                }

                if (position < block.images.length) {
                    block.images[position] = value;
                } else {
                    block.images.push(value);
                }
            }
        );

        slot.dataset.beImageSlot =
            String(position);

        return slot;
    }

    function createImageLayoutEditor(
        container,
        block,
        index
    ) {
        const content = block.content;

        const wrapper = makeElement(
            "div",
            "be-image-layout-editor"
        );

        const body = makeElement(
            "div",
            "be-image-layout-body"
        );

        const image = createImageSlot(container, block, 0);

        if (block.type === 3) {
            body.classList.add(
                "be-single-image-layout"
            );

            function applyWidth() {
                body.dataset.beImageWidth =
                    String(content.imageWidth);
            }

            const choices = [
                {
                    value: 1,
                    label: "Hele bredden",
                    diagram: makeLayoutDiagram(
                        1, 1, true
                    )
                },
                {
                    value: 2,
                    label: "Centreret",
                    diagram: makeLayoutDiagram(
                        1, 2, true
                    )
                }
            ];

            wrapper.appendChild(
                createLayoutChoices(
                    container,
                    "Billedets placering",
                    choices,
                    content.imageWidth,
                    value => {
                        content.imageWidth = value;
                        applyWidth();
                    }
                )
            );

            body.appendChild(image);
            applyWidth();
        }

        if (block.type === 4) {
            body.classList.add(
                "be-text-image-layout"
            );

            const text = makeElement(
                "div",
                "be-layout-writing"
            );

            text.appendChild(
                createRichTextEditor(
                    container,
                    block,
                    index
                )
            );

            function applyLayout() {
                body.dataset.beImagePosition =
                    String(content.imagePosition);

                body.dataset.beColumnRatio =
                    String(content.columnRatio);

                // Keep the DOM reading order consistent
                // with the visual order, including mobile.
                const imageFirst =
                    content.imagePosition === 1;

                if (imageFirst &&
                    body.firstElementChild !== image) {
                    body.prepend(image);
                } else if (
                    !imageFirst &&
                    body.firstElementChild !== text
                ) {
                    body.prepend(text);
                }
            }

            const positions = [
                {
                    value: 1,
                    label: "Billede til venstre",
                    diagram: makeLayoutDiagram(
                        1, 1, false
                    )
                },
                {
                    value: 2,
                    label: "Billede til h\u00f8jre",
                    diagram: makeLayoutDiagram(
                        2, 1, false
                    )
                }
            ];

            const ratioGroup = makeElement(
                "div",
                "be-layout-ratio-group"
            );

            function renderRatios() {
                const ratios = [
                    [2, "Mindre billede"],
                    [1, "Lige store"],
                    [3, "St\u00f8rre billede"]
                ].map(([value, label]) => ({
                    value,
                    label,
                    diagram: makeLayoutDiagram(
                        content.imagePosition,
                        value,
                        false
                    )
                }));

                ratioGroup.replaceChildren(
                    createLayoutChoices(
                        container,
                        "Billedets st\u00f8rrelse",
                        ratios,
                        content.columnRatio,
                        value => {
                            content.columnRatio =
                                value;

                            applyLayout();
                        }
                    )
                );
            }

            wrapper.appendChild(
                createLayoutChoices(
                    container,
                    "Billedets placering",
                    positions,
                    content.imagePosition,
                    value => {
                        content.imagePosition =
                            value;

                        applyLayout();
                        renderRatios();
                    }
                )
            );

            renderRatios();

            wrapper.appendChild(ratioGroup);

            body.append(text, image);
            applyLayout();
        }

        wrapper.appendChild(body);

        return wrapper;
    }

    function createGalleryLayoutEditor(container, block) {
        const wrapper = makeElement(
            "div",
            "be-gallery-layout-editor"
        );

        const gallery = makeElement(
            "div",
            "be-gallery-layout"
        );

        // A gallery uses its actual image count.
        // Empty galleries show two placeholder positions.
        // The third image becomes available through
        // the media editor in Stage 8.6.
        const count = Math.max(
            2,
            Math.min(3, block.images.length)
        );

        gallery.dataset.beGalleryColumns =
            String(count);

        for (let i = 0; i < count; i++) {
            gallery.appendChild(
                createImageSlot(container, block, i)
            );
        }

        wrapper.append(
            gallery,
            makeElement(
                "p",
                "be-help",
                "Et galleri kan indeholde to eller tre billeder."
            )
        );

        return wrapper;
    }

    // ---------- Existing content references ----------

    const referenceEndpoint =
        "/admin/blog-data/references/search";

    const referenceStores = new WeakMap();

    function referenceStore(container) {
        let store = referenceStores.get(container);

        if (!store) {
            store = {
                recipe: new Map(),
                article: new Map(),
                pending: new Map(),
                pickers: new Set(),
                generation: 0
            };

            referenceStores.set(container, store);
        }

        return store;
    }

    function referenceKind(block) {
        return block.type === 6
            ? "recipe"
            : "article";
    }

    function referenceId(block) {
        return block.type === 6
            ? block.recipeId
            : block.referencedArticleId;
    }

    function setReferenceId(block, id) {
        block.recipeId =
            block.type === 6 ? id : null;

        block.referencedArticleId =
            block.type === 7 ? id : null;
    }

    function validReferenceId(id) {
        return Number.isSafeInteger(id) &&
            id > 0 &&
            id <= 2147483647;
    }

    function validReferenceItem(item) {
        return item &&
            validReferenceId(item.id) &&
            typeof item.title === "string" &&
            item.title.length <= 200 &&
            typeof item.slug === "string" &&
            item.slug.length <= 200 &&
            Number.isSafeInteger(item.durationMinutes) &&
            item.durationMinutes >= 0 &&
            typeof item.isPublished === "boolean" &&
            (
                item.imagePath === null ||
                typeof item.imagePath === "string"
            );
    }

    function referenceImageUrl(item) {
        if (!item.isPublished ||
            typeof item.imagePath !== "string" ||
            item.imagePath.length > 500) {

            return null;
        }

        // Accept only ordinary relative WebP media paths.
        // Never allow external URLs, traversal or private
        // source-image identifiers.
        const parts = item.imagePath.split("/");

        if (!parts.length ||
            parts.some(part =>
                !/^[a-zA-Z0-9_-][a-zA-Z0-9_.-]*$/.test(part) ||
                part === "." ||
                part === ".."
            ) ||
            !parts[parts.length - 1]
                .toLowerCase().endsWith(".webp")) {

            return null;
        }

        return "/media/" +
            parts.map(encodeURIComponent).join("/");
    }

    async function fetchReferenceOptions(
        container,
        kind,
        search,
        selectedIds,
        signal
    ) {
        if (!["recipe", "article"].includes(kind) ||
            typeof search !== "string" ||
            search.length > 200 ||
            /[\u0000-\u001f\u007f]/.test(search) ||
            selectedIds.length > 200 ||
            !selectedIds.every(validReferenceId)) {

            throw new Error(
                "S\u00f8gningen er ugyldig."
            );
        }

        const parameters = new URLSearchParams();

        parameters.set("kind", kind);

        if (search.trim())
            parameters.set("search", search.trim());

        const articleId = stateFor(container).id;

        if (validReferenceId(articleId)) {
            parameters.set(
                "excludeArticleId",
                String(articleId)
            );
        }

        for (const id of new Set(selectedIds)) {
            parameters.append(
                "selectedId",
                String(id)
            );
        }

        const response = await fetch(
            referenceEndpoint + "?" +
                parameters.toString(),
            {
                method: "GET",
                credentials: "same-origin",
                cache: "no-store",
                redirect: "error",
                headers: {
                    "Accept": "application/json"
                },
                signal
            }
        );

        if (!response.ok) {
            if (response.status === 401 ||
                response.status === 403) {

                throw new Error(
                    "Din session er udl\u00f8bet. Log ind igen."
                );
            }

            if (response.status === 429) {
                throw new Error(
                    "For mange s\u00f8gninger. Pr\u00f8v igen om lidt."
                );
            }

            throw new Error(
                "Indholdet kunne ikke indl\u00e6ses."
            );
        }

        const contentType =
            response.headers.get("content-type") || "";

        if (!contentType.includes("application/json")) {
            throw new Error(
                "Svaret fra serveren kunne ikke l\u00e6ses."
            );
        }

        const result = await response.json();

        if (!result ||
            !Array.isArray(result.selected) ||
            !Array.isArray(result.matches) ||
            result.selected.length > selectedIds.length ||
            result.matches.length > 25 ||
            !result.selected.every(validReferenceItem) ||
            !result.matches.every(validReferenceItem)) {

            throw new Error(
                "Svaret fra serveren kunne ikke l\u00e6ses."
            );
        }

        const requested = new Set(selectedIds);
        const returned = new Set();

        for (const item of result.selected) {
            if (!requested.has(item.id) ||
                returned.has(item.id)) {

                throw new Error(
                    "Svaret fra serveren er ugyldigt."
                );
            }

            returned.add(item.id);
        }

        for (const item of result.matches) {
            if (requested.has(item.id) ||
                returned.has(item.id)) {

                throw new Error(
                    "Svaret fra serveren er ugyldigt."
                );
            }

            returned.add(item.id);
        }

        if (kind === "article" &&
            returned.has(articleId)) {

            throw new Error(
                "Blogindl\u00e6gget kan ikke henvise til sig selv."
            );
        }

        return result;
    }

    function makeReferenceCard(item, kind, selectable) {
        const card = makeElement(
            selectable ? "button" : "div",
            selectable
                ? "be-reference-card be-reference-result"
                : "be-reference-card be-reference-selected"
        );

        if (selectable) {
            card.type = "button";
            card.dataset.beReferenceResult = "";
        }

        const thumbnail = makeElement(
            "span",
            "be-reference-thumbnail"
        );

        thumbnail.setAttribute(
            "aria-hidden",
            "true"
        );

        const imageUrl = referenceImageUrl(item);

        function showPlaceholder() {
            thumbnail.replaceChildren(
                blockIcon(kind === "recipe" ? 6 : 7)
            );
        }

        if (imageUrl) {
            const image = makeElement("img");

            image.alt = "";
            image.loading = "lazy";
            image.decoding = "async";
            image.referrerPolicy = "no-referrer";

            image.addEventListener(
                "error",
                showPlaceholder,
                { once: true }
            );

            image.src = imageUrl;
            thumbnail.appendChild(image);
        } else {
            showPlaceholder();
        }

        const details = makeElement(
            "span",
            "be-reference-details"
        );

        details.appendChild(
            makeElement(
                "strong",
                "be-reference-title",
                item.title.trim() ||
                    "Uden titel"
            )
        );

        const duration = item.durationMinutes > 0
            ? kind === "recipe"
                ? `${item.durationMinutes} min.`
                : `${item.durationMinutes} min. l\u00e6sning`
            : "";

        const description = [
            duration,
            item.isPublished ? "" : "Kladde"
        ].filter(Boolean).join(" \u00b7 ");

        if (description) {
            details.appendChild(
                makeElement(
                    "span",
                    "be-reference-meta",
                    description
                )
            );
        }

        card.append(thumbnail, details);

        if (selectable) {
            const add = makeElement(
                "span",
                "be-reference-add",
                "+"
            );

            add.setAttribute("aria-hidden", "true");
            card.appendChild(add);
        } else {
            details.appendChild(
                makeElement(
                    "span",
                    "be-reference-link-label",
                    kind === "recipe"
                        ? "Se opskrift \u2192"
                        : "L\u00e6s blogindl\u00e6g \u2192"
                )
            );
        }

        return card;
    }

    function cancelReferencePicker(picker) {
        picker.generation++;

        clearTimeout(picker.timer);
        picker.timer = null;

        if (picker.controller) {
            picker.controller.abort();
            picker.controller = null;
        }

        picker.loading = false;
    }

    function disposeReferencePickers(container) {
        const store = referenceStore(container);

        store.generation++;

        for (const picker of store.pickers) {
            cancelReferencePicker(picker);
        }

        store.pickers.clear();

        for (const request of store.pending.values()) {
            request.controller.abort();
        }

        store.pending.clear();
    }

    async function restoreReferenceSelections(container) {
        const state = stateFor(container);
        const store = referenceStore(container);

        if (!state.builderReady ||
            !Array.isArray(state.blocks))
            return;

        const generation = store.generation;

        const tasks = ["recipe", "article"].map(
            async kind => {

                const ids = [...new Set(
                    state.blocks
                        .filter(block =>
                            block.type === (
                                kind === "recipe" ? 6 : 7
                            ))
                        .map(referenceId)
                        .filter(validReferenceId)
                )].filter(id => !store[kind].has(id));

                if (!ids.length)
                    return;

                const controller =
                    new AbortController();

                const pending = { controller };

                store.pending.set(kind, pending);

                const timeout = setTimeout(
                    () => controller.abort(),
                    15000
                );

                try {
                    const result =
                        await fetchReferenceOptions(
                            container,
                            kind,
                            "",
                            ids,
                            controller.signal
                        );

                    if (generation !== store.generation ||
                        !container.isConnected)
                        return;

                    const selected = new Map(
                        result.selected.map(
                            item => [item.id, item]
                        )
                    );

                    for (const id of ids) {
                        // null represents a confirmed missing
                        // reference, not a network failure.
                        store[kind].set(
                            id,
                            selected.get(id) || null
                        );
                    }

                    for (const item of result.matches) {
                        store[kind].set(item.id, item);
                    }

                    for (const picker of store.pickers) {
                        if (picker.kind === kind &&
                            picker.element.isConnected &&
                            !picker.open) {

                            picker.renderSelection();
                        }
                    }
                } catch {
                    if (generation !== store.generation ||
                        !container.isConnected)
                        return;

                    for (const picker of store.pickers) {
                        if (picker.kind === kind &&
                            picker.element.isConnected &&
                            !picker.open) {

                            picker.restoreFailed = true;
                            picker.renderSelection();
                        }
                    }
                } finally {
                    clearTimeout(timeout);

                    if (store.pending.get(kind) === pending)
                        store.pending.delete(kind);
                }
            }
        );

        await Promise.all(tasks);

        if (generation === store.generation &&
            container.isConnected &&
            state.previewMode) {

            renderArticlePreview(container);
        }
    }

    function createReferenceEditor(
        container,
        block,
        index
    ) {
        const state = stateFor(container);
        const store = referenceStore(container);

        const kind = referenceKind(block);

        const wrapper = makeElement(
            "div",
            "be-reference-editor"
        );

        const selection = makeElement(
            "div",
            "be-reference-selection"
        );

        const searchPanel = makeElement(
            "div",
            "be-reference-search-panel"
        );

        const searchLabel = makeElement(
            "label",
            "be-layout-label",
            kind === "recipe"
                ? "Find en opskrift"
                : "Find et blogindl\u00e6g"
        );

        const input = makeElement(
            "input",
            "be-reference-search"
        );

        input.type = "search";
        input.id = `be-reference-search-${index}`;
        input.maxLength = 200;
        input.autocomplete = "off";

        input.placeholder = kind === "recipe"
            ? "S\u00f8g efter en opskrift..."
            : "S\u00f8g efter et blogindl\u00e6g...";

        input.dataset.beReferenceSearch = "";

        searchLabel.htmlFor = input.id;

        const message = makeElement(
            "p",
            "be-reference-message"
        );

        message.setAttribute("role", "status");
        message.setAttribute("aria-live", "polite");

        const results = makeElement(
            "div",
            "be-reference-results"
        );

        const retry = makeElement(
            "button",
            "be-block-button",
            "Pr\u00f8v igen"
        );

        retry.type = "button";
        retry.hidden = true;

        const cancel = makeElement(
            "button",
            "be-block-button",
            "Annuller"
        );

        cancel.type = "button";

        searchPanel.append(
            searchLabel,
            input,
            message,
            results,
            retry,
            cancel
        );

        wrapper.append(selection, searchPanel);

        const picker = {
            element: wrapper,
            kind,
            open: false,
            timer: null,
            controller: null,
            generation: 0,
            loading: false,
            restoreFailed: false,
            renderSelection
        };

        store.pickers.add(picker);

        function showMessage(value) {
            message.textContent = value;
        }

        function makeAction(label, callback) {
            const button = makeElement(
                "button",
                "be-block-button",
                label
            );

            button.type = "button";
            button.disabled = state.busy;

            button.addEventListener("click", () => {
                if (!state.busy)
                    callback();
            });

            return button;
        }

        function closeSearch() {
            cancelReferencePicker(picker);

            picker.open = false;

            results.replaceChildren();
            input.value = "";

            renderSelection();

            selection.querySelector("button")?.focus();
        }

        function selectItem(item) {
            if (state.busy ||
                !validReferenceItem(item))
                return;

            if (kind === "article" &&
                item.id === state.id)
                return;

            store[kind].set(item.id, item);

            setReferenceId(block, item.id);

            picker.restoreFailed = false;

            markBlocksDirty(
                container,
                kind === "recipe"
                    ? "Opskrift valgt."
                    : "Blogindl\u00e6g valgt."
            );

            closeSearch();
        }

        function renderSelection() {
            if (picker.open)
                return;

            searchPanel.hidden = true;
            selection.hidden = false;

            selection.replaceChildren();

            const id = referenceId(block);
            const cached = store[kind].get(id);

            if (!validReferenceId(id)) {
                selection.appendChild(
                    makeElement(
                        "div",
                        "be-reference-empty",
                        kind === "recipe"
                            ? "V\u00e6lg en eksisterende opskrift."
                            : "V\u00e6lg et eksisterende blogindl\u00e6g."
                    )
                );
            } else if (cached) {
                selection.appendChild(
                    makeReferenceCard(
                        cached,
                        kind,
                        false
                    )
                );

                if (!cached.isPublished) {
                    selection.appendChild(
                        makeElement(
                            "p",
                            "be-reference-notice",
                            "Indholdet er ikke udgivet endnu. Det skal udgives, f\u00f8r denne henvisning kan udgives."
                        )
                    );
                }
            } else if (cached === null) {
                selection.appendChild(
                    makeElement(
                        "p",
                        "be-reference-notice",
                        "Det valgte indhold findes ikke l\u00e6ngere. V\u00e6lg noget andet."
                    )
                );
            } else if (picker.restoreFailed) {
                selection.appendChild(
                    makeElement(
                        "p",
                        "be-reference-notice",
                        "Henvisningen kunne ikke indl\u00e6ses. Dit valg er bevaret."
                    )
                );
            } else {
                selection.appendChild(
                    makeElement(
                        "p",
                        "be-reference-message",
                        "Indl\u00e6ser valgt indhold..."
                    )
                );
            }

            const actions = makeElement(
                "div",
                "be-reference-actions"
            );

            actions.appendChild(
                makeAction(
                    validReferenceId(id)
                        ? "V\u00e6lg en anden"
                        : kind === "recipe"
                            ? "V\u00e6lg opskrift"
                            : "V\u00e6lg blogindl\u00e6g",
                    openSearch
                )
            );

            if (validReferenceId(id)) {
                actions.appendChild(
                    makeAction("Fjern valg", () => {
                        setReferenceId(block, null);

                        picker.restoreFailed = false;

                        markBlocksDirty(
                            container,
                            "Henvisning fjernet."
                        );

                        renderSelection();
                        selection.querySelector("button")
                            ?.focus();
                    })
                );
            }

            if (picker.restoreFailed) {
                actions.appendChild(
                    makeAction("Pr\u00f8v igen", () => {
                        picker.restoreFailed = false;
                        renderSelection();
                        restoreReferenceSelections(container);
                    })
                );
            }

            selection.appendChild(actions);
        }

        async function runSearch() {
            cancelReferencePicker(picker);

            if (!picker.open ||
                state.busy ||
                !wrapper.isConnected ||
                !container.isConnected)
                return;

            const generation = picker.generation;
            const controller = new AbortController();

            picker.controller = controller;
            picker.loading = true;

            const timeout = setTimeout(
                () => controller.abort(),
                15000
            );

            searchPanel.setAttribute(
                "aria-busy",
                "true"
            );

            retry.hidden = true;
            results.replaceChildren();

            showMessage("S\u00f8ger...");

            try {
                const id = referenceId(block);

                const selectedIds = validReferenceId(id)
                    ? [id]
                    : [];

                const response =
                    await fetchReferenceOptions(
                        container,
                        kind,
                        input.value.trim(),
                        selectedIds,
                        controller.signal
                    );

                if (generation !== picker.generation ||
                    !picker.open ||
                    !wrapper.isConnected ||
                    !container.isConnected)
                    return;

                if (validReferenceId(id)) {
                    const selected = response.selected.find(
                        item => item.id === id
                    );

                    store[kind].set(
                        id,
                        selected || null
                    );
                }

                const fragment =
                    document.createDocumentFragment();

                for (const item of response.matches) {
                    store[kind].set(item.id, item);

                    const card = makeReferenceCard(
                        item,
                        kind,
                        true
                    );

                    card.disabled = state.busy;

                    card.addEventListener(
                        "click",
                        () => selectItem(item)
                    );

                    fragment.appendChild(card);
                }

                results.replaceChildren(fragment);

                showMessage(
                    response.matches.length === 0
                        ? "Ingen resultater fundet."
                        : response.matches.length === 25
                            ? "Viser 25 resultater. S\u00f8g for at finde flere."
                            : `${response.matches.length} resultater`
                );
            } catch (failure) {
                if (generation !== picker.generation ||
                    !picker.open ||
                    !wrapper.isConnected)
                    return;

                showMessage(
                    failure.name === "AbortError"
                        ? "S\u00f8gningen tog for lang tid."
                        : failure instanceof TypeError
                            ? "Der kunne ikke oprettes forbindelse."
                            : failure.message ||
                                "S\u00f8gningen mislykkedes."
                );

                retry.hidden = false;
            } finally {
                clearTimeout(timeout);

                if (generation === picker.generation) {
                    picker.loading = false;
                    picker.controller = null;

                    searchPanel.setAttribute(
                        "aria-busy",
                        "false"
                    );
                }
            }
        }

        function openSearch() {
            if (state.busy)
                return;

            // Keep only one active search picker at a time.
            for (const other of store.pickers) {
                if (other !== picker && other.open) {
                    cancelReferencePicker(other);
                    other.open = false;
                    other.renderSelection();
                }
            }

            picker.open = true;

            selection.hidden = true;
            searchPanel.hidden = false;

            cancel.hidden =
                !validReferenceId(referenceId(block));

            input.focus();

            runSearch();
        }

        input.addEventListener("input", () => {
            cancelReferencePicker(picker);

            results.replaceChildren();
            retry.hidden = true;

            if (state.busy)
                return;

            showMessage("S\u00f8ger...");

            picker.timer = setTimeout(
                runSearch,
                350
            );
        });

        input.addEventListener("keydown", event => {
            if (event.key === "Enter") {
                event.preventDefault();

                runSearch();
            } else if (event.key === "Escape") {
                event.preventDefault();
                closeSearch();
            }
        });

        cancel.addEventListener("click", closeSearch);
        retry.addEventListener("click", runSearch);

        renderSelection();

        return wrapper;
    }

    function syncReferenceControls(container, busy) {
        const store = referenceStore(container);

        if (!busy)
            return;

        // Cancel read requests during the save operation.
        // Keep the selected IDs and all article content.
        for (const picker of store.pickers) {
            cancelReferencePicker(picker);

            if (picker.open) {
                picker.open = false;
                picker.renderSelection();
            }
        }
    }

    // ---------- Professional content blocks ----------

    function makeContentButton(
        container,
        label,
        callback
    ) {
        const button = makeElement(
            "button",
            "be-block-button",
            label
        );

        button.type = "button";
        button.disabled = stateFor(container).busy;

        button.addEventListener("click", () => {
            if (!stateFor(container).busy)
                callback();
        });

        return button;
    }

    function makeContentField(
        container,
        label,
        value,
        maximum,
        callback,
        options = {}
    ) {
        const wrapper = makeElement(
            "label",
            "be-professional-field"
        );

        const caption = makeElement(
            "span",
            "be-layout-label",
            label
        );

        const input = makeElement(
            options.multiline ? "textarea" : "input",
            "be-professional-input"
        );

        if (!options.multiline)
            input.type = options.type || "text";
        else
            input.rows = options.rows || 2;

        input.maxLength = maximum;
        input.value = value ?? "";

        input.disabled =
            stateFor(container).busy;

        input.dataset.beBlockInput = "";

        if (options.placeholder) {
            input.placeholder =
                options.placeholder;
        }

        if (options.inputMode) {
            input.inputMode =
                options.inputMode;
        }

        input.addEventListener("input", () => {
            if (stateFor(container).busy)
                return;

            callback(input.value);

            markBlocksDirty(container);
        });

        wrapper.append(caption, input);

        return wrapper;
    }

    // ---------- Highlighted text ----------

    function createHighlightEditor(
        container,
        block,
        index
    ) {
        const wrapper = makeElement(
            "div",
            "be-highlight-editor"
        );

        const heading = makeElement(
            "div",
            "be-highlight-heading"
        );

        heading.appendChild(blockIcon(8));

        heading.appendChild(
            makeContentField(
                container,
                "Overskrift (valgfri)",
                block.content.heading,
                builderLimits(container).heading,
                value => {
                    block.content.heading =
                        value.trim() ? value : null;
                },
                {
                    placeholder: "F.eks. V\u00e6rd at vide"
                }
            )
        );

        wrapper.append(
            heading,
            createRichTextEditor(
                container,
                block,
                index
            )
        );

        return wrapper;
    }

    // ---------- Editable tables ----------

    function createTableEditor(
        container,
        block
    ) {
        const state = stateFor(container);
        const limits = builderLimits(container);

        const wrapper = makeElement(
            "div",
            "be-table-editor"
        );

        if (!block.content.table) {
            block.content.table = {
                headers: ["", ""],
                rows: [["", ""]],
                caption: null
            };
        }

        const table = block.content.table;

        const body = makeElement(
            "div",
            "be-table-editor-body"
        );

        const feedback = makeElement(
            "p",
            "be-professional-feedback"
        );

        feedback.setAttribute("role", "status");
        feedback.setAttribute("aria-live", "polite");

        function announce(message) {
            feedback.textContent = message;
        }

        function changed(message) {
            markBlocksDirty(container, message);
            announce(message);
        }

        function confirmRemoval(message) {
            return window.confirm(message);
        }

        function createCellEditor(
            value,
            label,
            callback,
            header = false
        ) {
            const input = makeElement(
                "textarea",
                "be-table-cell-input"
            );

            input.rows = 2;
            input.maxLength = limits.tableCell;
            input.value = value ?? "";
            input.disabled = state.busy;

            input.placeholder = header
                ? "Overskrift"
                : "Skriv tekst";

            input.dataset.beBlockInput = "";

            input.setAttribute(
                "aria-label",
                label
            );

            input.addEventListener("input", () => {
                if (state.busy)
                    return;

                callback(input.value);
                markBlocksDirty(container);
            });

            return input;
        }

        function tableAction(
            label,
            callback,
            disabled = false
        ) {
            const button = makeContentButton(
                container,
                label,
                callback
            );

            button.disabled =
                state.busy || disabled;

            button.dataset.beProfessionalDisabled =
                String(disabled);

            return button;
        }

        function renderTable() {
            const scroll = makeElement(
                "div",
                "be-table-scroll"
            );

            scroll.tabIndex = 0;

            scroll.setAttribute(
                "role",
                "region"
            );

            scroll.setAttribute(
                "aria-label",
                "Rediger tabel. Rul vandret ved behov."
            );

            const grid = makeElement(
                "table",
                "be-editable-table"
            );

            const head = document.createElement(
                "thead"
            );

            const headerRow = document.createElement(
                "tr"
            );

            table.headers.forEach((value, column) => {
                const cell = document.createElement(
                    "th"
                );

                cell.scope = "col";

                const controls = makeElement(
                    "div",
                    "be-table-header-controls"
                );

                controls.appendChild(
                    createCellEditor(
                        value,
                        `Overskrift for kolonne ${column + 1}`,
                        next => {
                            table.headers[column] = next;
                        },
                        true
                    )
                );

                const remove = tableAction(
                    "Fjern kolonne",
                    () => {
                        if (table.headers.length <= 1)
                            return;

                        if (!confirmRemoval(
                            `Vil du fjerne kolonne ${column + 1} og dens indhold?`
                        )) {
                            return;
                        }

                        table.headers.splice(
                            column,
                            1
                        );

                        for (const row of table.rows)
                            row.splice(column, 1);

                        changed("Kolonne fjernet.");
                        renderTable();

                        body.querySelector(
                            "[data-be-add-column]"
                        )?.focus();
                    },
                    table.headers.length <= 1
                );

                remove.setAttribute(
                    "aria-label",
                    `Fjern kolonne ${column + 1}`
                );

                controls.appendChild(remove);
                cell.appendChild(controls);
                headerRow.appendChild(cell);
            });

            const actionHeader =
                document.createElement("th");

            actionHeader.scope = "col";
            actionHeader.textContent = "R\u00e6kke";

            headerRow.appendChild(actionHeader);
            head.appendChild(headerRow);

            const tbody =
                document.createElement("tbody");

            table.rows.forEach((row, rowIndex) => {
                const tr =
                    document.createElement("tr");

                row.forEach((value, column) => {
                    const cell =
                        document.createElement("td");

                    const input = createCellEditor(
                        value,
                        `R\u00e6kke ${rowIndex + 1}, kolonne ${column + 1}`,
                        next => {
                            row[column] = next;
                        }
                    );

                    input.dataset.beTableRow =
                        String(rowIndex);

                    input.dataset.beTableColumn =
                        String(column);

                    cell.appendChild(input);
                    tr.appendChild(cell);
                });

                const actions =
                    document.createElement("td");

                const remove = tableAction(
                    "Fjern",
                    () => {
                        if (!confirmRemoval(
                            `Vil du fjerne r\u00e6kke ${rowIndex + 1}?`
                        )) {
                            return;
                        }

                        table.rows.splice(
                            rowIndex,
                            1
                        );

                        changed("R\u00e6kke fjernet.");
                        renderTable();

                        body.querySelector(
                            "[data-be-add-row]"
                        )?.focus();
                    }
                );

                remove.setAttribute(
                    "aria-label",
                    `Fjern r\u00e6kke ${rowIndex + 1}`
                );

                actions.appendChild(remove);
                tr.appendChild(actions);
                tbody.appendChild(tr);
            });

            grid.append(head, tbody);
            scroll.appendChild(grid);

            const actions = makeElement(
                "div",
                "be-professional-actions"
            );

            const addRow = tableAction(
                "+ Tilf\u00f8j r\u00e6kke",
                () => {
                    if (table.rows.length >= limits.tableRows)
                        return;

                    table.rows.push(
                        table.headers.map(() => "")
                    );

                    const index =
                        table.rows.length - 1;

                    changed("R\u00e6kke tilf\u00f8jet.");
                    renderTable();

                    body.querySelector(
                        `[data-be-table-row="${index}"][data-be-table-column="0"]`
                    )?.focus();
                },
                table.rows.length >= limits.tableRows
            );

            addRow.dataset.beAddRow = "";

            const addColumn = tableAction(
                "+ Tilf\u00f8j kolonne",
                () => {
                    if (table.headers.length >=
                        limits.tableColumns) {
                        return;
                    }

                    table.headers.push("");

                    for (const row of table.rows)
                        row.push("");

                    changed("Kolonne tilf\u00f8jet.");
                    renderTable();

                    const headers =
                        body.querySelectorAll(
                            "thead textarea"
                        );

                    headers[
                        headers.length - 1
                    ]?.focus();
                },
                table.headers.length >=
                    limits.tableColumns
            );

            addColumn.dataset.beAddColumn = "";

            actions.append(addRow, addColumn);

            body.replaceChildren(
                scroll,
                actions,
                makeElement(
                    "p",
                    "be-help",
                    `${table.rows.length} r\u00e6kker og ${table.headers.length} kolonner.`
                )
            );
        }

        wrapper.append(
            makeContentField(
                container,
                "Tabeltekst (valgfri)",
                table.caption,
                limits.caption,
                value => {
                    table.caption =
                        value.trim() ? value : null;
                },
                {
                    placeholder: "Hvad viser tabellen?"
                }
            ),
            body,
            feedback
        );

        renderTable();

        return wrapper;
    }

    // ---------- Sources ----------

    function createSourcesEditor(
        container,
        block
    ) {
        const state = stateFor(container);
        const limits = builderLimits(container);

        const wrapper = makeElement(
            "div",
            "be-sources-editor"
        );

        const list = makeElement(
            "div",
            "be-source-list"
        );

        const feedback = makeElement(
            "p",
            "be-professional-feedback"
        );

        feedback.setAttribute("role", "status");
        feedback.setAttribute("aria-live", "polite");

        function announce(message) {
            feedback.textContent = message;
        }

        const addSource = makeContentButton(
            container,
            "+ Tilf\u00f8j kilde",
            () => {
                if (block.content.sources.length >=
                    limits.sources) {
                    return;
                }

                block.content.sources.push({
                    title: "",
                    author: null,
                    publication: null,
                    year: null,
                    url: null
                });

                markBlocksDirty(
                    container,
                    "Kilde tilf\u00f8jet."
                );

                announce("Kilde tilf\u00f8jet.");

                renderSources();

                const fields = list.querySelectorAll(
                    "[data-be-source-title]"
                );

                fields[
                    fields.length - 1
                ]?.focus();
            }
        );

        function renderSources() {
            const fragment =
                document.createDocumentFragment();

            if (!block.content.sources.length) {
                fragment.appendChild(
                    makeElement(
                        "p",
                        "be-reference-empty",
                        "Tilf\u00f8j de kilder, du har brugt i dit blogindl\u00e6g."
                    )
                );
            }

            block.content.sources.forEach(
                (source, index) => {
                    const section = makeElement(
                        "section",
                        "be-source-card"
                    );

                    section.setAttribute(
                        "aria-label",
                        `Kilde ${index + 1}`
                    );

                    const header = makeElement(
                        "div",
                        "be-source-header"
                    );

                    const title = makeElement(
                        "strong",
                        "be-layout-label",
                        `Kilde ${index + 1}`
                    );

                    const remove = makeContentButton(
                        container,
                        "Fjern kilde",
                        () => {
                            if (!window.confirm(
                                `Vil du fjerne kilde ${index + 1}?`
                            )) {
                                return;
                            }

                            block.content.sources.splice(
                                index,
                                1
                            );

                            markBlocksDirty(
                                container,
                                "Kilde fjernet."
                            );

                            announce("Kilde fjernet.");
                            renderSources();
                            addSource.focus();
                        }
                    );

                    remove.setAttribute(
                        "aria-label",
                        `Fjern kilde ${index + 1}`
                    );

                    header.append(title, remove);

                    const titleField = makeContentField(
                        container,
                        "Kildens titel",
                        source.title,
                        500,
                        value => {
                            source.title = value;
                        },
                        {
                            placeholder:
                                "Titel p\u00e5 artikel eller publikation"
                        }
                    );

                    titleField.querySelector(
                        "input"
                    ).dataset.beSourceTitle = "";

                    const author = makeContentField(
                        container,
                        "Forfatter eller organisation (valgfri)",
                        source.author,
                        500,
                        value => {
                            source.author =
                                value.trim()
                                    ? value
                                    : null;
                        }
                    );

                    const publication =
                        makeContentField(
                            container,
                            "Udgiver eller tidsskrift (valgfri)",
                            source.publication,
                            500,
                            value => {
                                source.publication =
                                    value.trim()
                                        ? value
                                        : null;
                            }
                        );

                    const year = makeContentField(
                        container,
                        "Udgivelses\u00e5r (valgfri)",
                        source.year,
                        4,
                        value => {
                            const entered = value.trim();

                            if (!entered) {
                                source.year = null;
                            } else if (
                                /^\d{1,4}$/.test(entered) &&
                                Number(entered) >= 1
                            ) {
                                source.year =
                                    Number(entered);
                            } else {
                                // Retain invalid input for
                                // correction instead of
                                // silently discarding it.
                                source.year = entered;
                            }
                        },
                        {
                            inputMode: "numeric",
                            placeholder: "F.eks. 2025"
                        }
                    );

                    const url = makeContentField(
                        container,
                        "Link (valgfri)",
                        source.url,
                        limits.url,
                        value => {
                            source.url =
                                value.trim() || null;
                        },
                        {
                            inputMode: "url",
                            placeholder: "https://"
                        }
                    );

                    section.append(
                        header,
                        titleField,
                        author,
                        publication,
                        year,
                        url
                    );

                    fragment.appendChild(section);
                }
            );

            list.replaceChildren(fragment);

            const full =
                block.content.sources.length >=
                    limits.sources;

            addSource.disabled =
                state.busy || full;

            addSource.dataset.beProfessionalDisabled =
                String(full);
        }

        wrapper.append(
            makeElement(
                "p",
                "be-help",
                "Angiv de oplysninger, der er relevante for hver kilde. Du beh\u00f8ver ikke udfylde alle felter."
            ),
            list,
            addSource,
            feedback
        );

        renderSources();

        return wrapper;
    }

    function validateProfessionalBlocks(
        container,
        state,
        publishing
    ) {
        const limits = builderLimits(container);

        for (let i = 0; i < state.blocks.length; i++) {
            const block = state.blocks[i];
            const position = i + 1;

            if (block.type === 9) {
                const table = block.content.table;

                if (!table ||
                    !Array.isArray(table.headers) ||
                    !Array.isArray(table.rows) ||
                    table.headers.length < 1 ||
                    table.headers.length > limits.tableColumns ||
                    table.rows.length > limits.tableRows) {

                    throw new Error(
                        `Kontroll\u00e9r tabellen i blok ${position}.`
                    );
                }

                if (table.headers.some(
                    value =>
                        typeof value !== "string" ||
                        value.length > limits.tableCell
                )) {
                    throw new Error(
                        `En kolonneoverskrift i tabel ${position} er ugyldig eller for lang.`
                    );
                }

                for (const row of table.rows) {
                    if (!Array.isArray(row) ||
                        row.length !== table.headers.length ||
                        row.some(
                            value =>
                                typeof value !== "string" ||
                                value.length > limits.tableCell
                        )) {

                        throw new Error(
                            `Kontroll\u00e9r r\u00e6kkerne i tabel ${position}.`
                        );
                    }
                }

                if (publishing &&
                    (
                        table.rows.length === 0 ||
                        table.headers.some(
                            value => !value.trim()
                        )
                    )) {

                    throw new Error(
                        `Udfyld kolonneoverskrifterne og tilf\u00f8j mindst en r\u00e6kke i tabel ${position}.`
                    );
                }
            }

            if (block.type === 10) {
                const sources =
                    block.content.sources;

                if (!Array.isArray(sources) ||
                    sources.length > limits.sources) {

                    throw new Error(
                        `Kontroll\u00e9r kilderne i blok ${position}.`
                    );
                }

                if (publishing &&
                    !sources.length) {

                    throw new Error(
                        `Tilf\u00f8j en kilde i blok ${position}, eller fjern kildeblokken.`
                    );
                }

                for (let j = 0; j < sources.length; j++) {
                    const source = sources[j];

                    if (!source ||
                        typeof source.title !== "string") {

                        throw new Error(
                            `Kilde ${j + 1} i blok ${position} er ugyldig.`
                        );
                    }

                    if (publishing &&
                        !source.title.trim()) {

                        throw new Error(
                            `Udfyld titlen p\u00e5 kilde ${j + 1} i blok ${position}.`
                        );
                    }

                    if (source.year !== null &&
                        source.year !== undefined &&
                        (
                            !Number.isInteger(source.year) ||
                            source.year < 1 ||
                            source.year > 9999
                        )) {

                        throw new Error(
                            `Kontroll\u00e9r udgivelses\u00e5ret for kilde ${j + 1} i blok ${position}.`
                        );
                    }

                    if (source.url &&
                        !safeTextLink(
                            source.url,
                            limits.url
                        )) {

                        throw new Error(
                            `Kontroll\u00e9r linket til kilde ${j + 1} i blok ${position}. Linket skal begynde med https://.`
                        );
                    }
                }
            }
        }
    }

    function syncProfessionalControls(container) {
        const state = stateFor(container);

        for (const button of
            container.querySelectorAll(
                "[data-be-professional-disabled]"
            )) {

            button.disabled =
                state.busy ||
                button.dataset.beProfessionalDisabled ===
                    "true";
        }
    }

    // ---------- Unsaved article preview ----------

    function previewTextRuns(parent, runs) {
        if (!Array.isArray(runs))
            return;

        for (const run of runs) {
            if (!run ||
                typeof run.text !== "string")
                continue;

            let node = document.createTextNode(
                run.text
            );

            if (run.bold) {
                const strong =
                    document.createElement("strong");

                strong.appendChild(node);
                node = strong;
            }

            if (run.italic) {
                const emphasis =
                    document.createElement("em");

                emphasis.appendChild(node);
                node = emphasis;
            }

            if (safeTextLink(run.link, 2048)) {
                // Links are styled but deliberately
                // inactive inside the editing preview.
                const link = makeElement(
                    "span",
                    "be-preview-link"
                );

                link.appendChild(node);
                node = link;
            }

            parent.appendChild(node);
        }
    }

    function previewParagraphs(parent, paragraphs) {
        if (!Array.isArray(paragraphs))
            return;

        let activeList = null;
        let activeType = null;

        for (const paragraph of paragraphs) {
            if (!paragraph ||
                !Array.isArray(paragraph.runs))
                continue;

            const listType =
                paragraph.type === 2 ? "ul" :
                paragraph.type === 3 ? "ol" :
                null;

            let node;

            if (listType) {
                if (!activeList ||
                    activeType !== listType) {

                    activeList =
                        document.createElement(listType);

                    parent.appendChild(activeList);
                    activeType = listType;
                }

                node = document.createElement("li");
                activeList.appendChild(node);
            } else {
                activeList = null;
                activeType = null;

                node = document.createElement("p");
                parent.appendChild(node);
            }

            node.className = "be-preview-paragraph";

            node.dataset.beAlignment =
                String(
                    [1, 2, 3].includes(
                        paragraph.alignment
                    )
                        ? paragraph.alignment
                        : 1
                );

            previewTextRuns(
                node,
                paragraph.runs
            );

            if (!node.textContent) {
                node.appendChild(
                    document.createElement("br")
                );
            }
        }
    }

    function previewImagePlacement(placement) {
        const figure = makeElement(
            "figure",
            "be-preview-figure"
        );

        figure.dataset.beImageFormat =
            String(placement?.format || 1);

        const container = editor();

        if (container &&
            placement &&
            imagePlacementValid(placement)) {

            figure.appendChild(
                createPlacementPicture(
                    container,
                    placement
                )
            );
        } else {
            const placeholder = makeElement(
                "div",
                "be-preview-image-placeholder"
            );

            placeholder.append(
                blockIcon(3),
                makeElement(
                    "span",
                    "",
                    "Intet billede valgt"
                )
            );

            figure.appendChild(placeholder);
        }

        if (typeof placement?.caption === "string" &&
            placement.caption.trim()) {

            figure.appendChild(
                makeElement(
                    "figcaption",
                    "",
                    placement.caption
                )
            );
        }

        return figure;
    }

    function previewImageBlock(block) {
        const wrapper = makeElement(
            "div",
            "be-preview-single-image"
        );

        wrapper.dataset.beImageWidth =
            String(block.content.imageWidth || 1);

        wrapper.appendChild(
            previewImagePlacement(
                block.images[0]
            )
        );

        return wrapper;
    }

    function previewTextImageBlock(block) {
        const wrapper = makeElement(
            "div",
            "be-preview-text-image"
        );

        const imagePosition =
            block.content.imagePosition === 1 ? 1 : 2;

        const ratio =
            [1, 2, 3].includes(
                block.content.columnRatio
            )
                ? block.content.columnRatio
                : 1;

        wrapper.dataset.beImagePosition =
            String(imagePosition);

        wrapper.dataset.beColumnRatio =
            String(ratio);

        const text = makeElement(
            "div",
            "be-preview-writing"
        );

        previewParagraphs(
            text,
            block.content.paragraphs
        );

        const image = previewImagePlacement(
            block.images[0]
        );

        if (imagePosition === 1)
            wrapper.append(image, text);
        else
            wrapper.append(text, image);

        return wrapper;
    }

    function previewGalleryBlock(block) {
        const gallery = makeElement(
            "div",
            "be-preview-gallery"
        );

        const count = Math.max(
            2,
            Math.min(3, block.images.length)
        );

        gallery.dataset.beGalleryColumns =
            String(count);

        for (let i = 0; i < count; i++) {
            gallery.appendChild(
                previewImagePlacement(
                    block.images[i]
                )
            );
        }

        return gallery;
    }

    function previewReferenceBlock(
        container,
        block
    ) {
        const kind = referenceKind(block);
        const id = referenceId(block);

        const item =
            referenceStore(container)[kind].get(id);

        if (!item || !item.isPublished) {
            return makeElement(
                "p",
                "be-preview-unavailable",
                !validReferenceId(id)
                    ? "Der er endnu ikke valgt en henvisning."
                    : item && !item.isPublished
                        ? "Henvisningen er endnu ikke udgivet."
                        : "Henvisningen kunne ikke vises."
            );
        }

        const card = makeElement(
            "div",
            "be-preview-reference"
        );

        const thumbnail = makeElement(
            "div",
            "be-preview-reference-image"
        );

        const imageUrl =
            referenceImageUrl(item);

        function fallback() {
            thumbnail.replaceChildren(
                blockIcon(kind === "recipe" ? 6 : 7)
            );
        }

        if (imageUrl) {
            const image =
                document.createElement("img");

            image.alt = "";
            image.loading = "lazy";
            image.decoding = "async";
            image.referrerPolicy = "no-referrer";

            image.addEventListener(
                "error",
                fallback,
                { once: true }
            );

            image.src = imageUrl;
            thumbnail.appendChild(image);
        } else {
            fallback();
        }

        const details = makeElement(
            "div",
            "be-preview-reference-details"
        );

        details.appendChild(
            makeElement(
                "strong",
                "be-preview-reference-title",
                item.title || "Uden titel"
            )
        );

        if (item.durationMinutes > 0) {
            details.appendChild(
                makeElement(
                    "span",
                    "be-preview-reference-duration",
                    kind === "recipe"
                        ? `${item.durationMinutes} min.`
                        : `${item.durationMinutes} min. l\u00e6sning`
                )
            );
        }

        details.appendChild(
            makeElement(
                "span",
                "be-preview-reference-label",
                kind === "recipe"
                    ? "Se opskrift \u2192"
                    : "L\u00e6s blogindl\u00e6g \u2192"
            )
        );

        card.append(thumbnail, details);

        return card;
    }

    function previewHighlightBlock(block) {
        const highlight = makeElement(
            "aside",
            "be-preview-highlight"
        );

        if (block.content.heading?.trim()) {
            highlight.appendChild(
                makeElement(
                    "h3",
                    "",
                    block.content.heading
                )
            );
        }

        previewParagraphs(
            highlight,
            block.content.paragraphs
        );

        return highlight;
    }

    function previewTableBlock(block) {
        const wrapper = makeElement(
            "div",
            "be-preview-table-wrapper"
        );

        const model = block.content.table;

        if (!model ||
            !Array.isArray(model.headers) ||
            !Array.isArray(model.rows)) {

            return wrapper;
        }

        wrapper.tabIndex = 0;

        wrapper.setAttribute(
            "role",
            "region"
        );

        wrapper.setAttribute(
            "aria-label",
            model.caption || "Tabel"
        );

        const table = makeElement(
            "table",
            "be-preview-table"
        );

        if (model.caption?.trim()) {
            table.appendChild(
                makeElement(
                    "caption",
                    "",
                    model.caption
                )
            );
        }

        const head =
            document.createElement("thead");

        const headerRow =
            document.createElement("tr");

        for (const value of model.headers) {
            const cell = makeElement(
                "th",
                "",
                typeof value === "string" ? value : ""
            );

            cell.scope = "col";
            headerRow.appendChild(cell);
        }

        head.appendChild(headerRow);

        const body =
            document.createElement("tbody");

        for (const row of model.rows) {
            if (!Array.isArray(row))
                continue;

            const tr =
                document.createElement("tr");

            for (const value of row) {
                tr.appendChild(
                    makeElement(
                        "td",
                        "",
                        typeof value === "string" ? value : ""
                    )
                );
            }

            body.appendChild(tr);
        }

        table.append(head, body);
        wrapper.appendChild(table);

        return wrapper;
    }

    function previewSourcesBlock(block) {
        const wrapper = makeElement(
            "section",
            "be-preview-sources"
        );

        wrapper.appendChild(
            makeElement("h2", "", "Kilder")
        );

        const list =
            document.createElement("ol");

        for (const source of block.content.sources) {
            if (!source)
                continue;

            const fields = [
                source.author,
                source.title,
                source.publication,
                Number.isInteger(source.year)
                    ? String(source.year)
                    : ""
            ].filter(value =>
                typeof value === "string" &&
                value.trim()
            );

            if (!fields.length && !source.url)
                continue;

            const item =
                document.createElement("li");

            item.appendChild(
                document.createTextNode(
                    fields.join(". ")
                )
            );

            if (safeTextLink(source.url, 2048)) {
                item.appendChild(
                    document.createTextNode(" ")
                );

                item.appendChild(
                    makeElement(
                        "span",
                        "be-preview-link",
                        "Se kilde"
                    )
                );
            }

            list.appendChild(item);
        }

        wrapper.appendChild(list);

        return wrapper;
    }

    function renderPreviewBlock(
        container,
        block
    ) {
        switch (block.type) {
            case 1: {
                const text = makeElement(
                    "div",
                    "be-preview-writing"
                );

                previewParagraphs(
                    text,
                    block.content.paragraphs
                );

                return text;
            }

            case 2:
                return makeElement(
                    block.content.headingLevel === 3
                        ? "h3"
                        : "h2",
                    "",
                    block.content.heading || ""
                );

            case 3:
                return previewImageBlock(block);

            case 4:
                return previewTextImageBlock(block);

            case 5:
                return previewGalleryBlock(block);

            case 6:
            case 7:
                return previewReferenceBlock(
                    container,
                    block
                );

            case 8:
                return previewHighlightBlock(block);

            case 9:
                return previewTableBlock(block);

            case 10:
                return previewSourcesBlock(block);

            case 11:
                return makeElement(
                    "hr",
                    "be-preview-divider"
                );

            default:
                return null;
        }
    }

    function renderArticlePreview(container) {
        const state = stateFor(container);

        if (!state.builderReady ||
            !state.previewMode ||
            !Array.isArray(state.blocks))
            return;

        const article = find(
            container,
            "[data-be-preview-article]"
        );

        if (!article)
            return;

        const title = find(
            container,
            "[data-be-title]"
        ).value.trim();

        const description = find(
            container,
            "[data-be-description]"
        ).value.trim();

        const category = find(
            container,
            "[data-be-category]"
        );

        const fragment =
            document.createDocumentFragment();

        const header = makeElement(
            "header",
            "be-preview-header"
        );

        if (category.value) {
            const selected =
                category.selectedOptions[0];

            if (selected) {
                header.appendChild(
                    makeElement(
                        "p",
                        "be-preview-category",
                        selected.textContent.trim()
                    )
                );
            }
        }

        header.appendChild(
            makeElement(
                "h1",
                "",
                title || "Uden titel"
            )
        );

        if (description) {
            header.appendChild(
                makeElement(
                    "p",
                    "be-preview-intro",
                    description
                )
            );
        }

        header.appendChild(
            makeElement(
                "p",
                "be-preview-author",
                "Af Emma Lykke Skov \u00b7 Klinisk di\u00e6tist"
            )
        );

        fragment.appendChild(header);

        // A saved cover is available from the baseline
        // after retrieval. Stage 8.6 will extend this
        // to the current editable cover placement.
        if (state.coverImage) {
            fragment.appendChild(
                previewImagePlacement(
                    state.coverImage
                )
            );
        }

        const content = makeElement(
            "div",
            "be-preview-content"
        );

        if (state.blocks.length === 0) {
            content.appendChild(
                makeElement(
                    "p",
                    "be-preview-unavailable",
                    "Blogindl\u00e6gget har endnu ikke noget indhold."
                )
            );
        }

        for (const block of state.blocks) {
            const rendered = renderPreviewBlock(
                container,
                block
            );

            if (rendered)
                content.appendChild(rendered);
        }

        fragment.appendChild(content);

        article.replaceChildren(fragment);
    }

    function syncPreviewMode(container) {
        const state = stateFor(container);

        const panel = find(
            container,
            "[data-be-preview-panel]"
        );

        const list = find(
            container,
            "[data-be-block-list]"
        );

        const devices = find(
            container,
            "[data-be-preview-devices]"
        );

        const statusNode = find(
            container,
            "[data-be-builder-status]"
        );

        if (!panel || !list || !devices)
            return;

        panel.hidden = !state.previewMode;
        list.hidden = state.previewMode;
        devices.hidden = !state.previewMode;

        if (statusNode)
            statusNode.hidden = state.previewMode;

        panel.dataset.bePreviewSize =
            state.previewDevice;

        for (const button of
            container.querySelectorAll(
                "[data-be-preview-mode]"
            )) {

            button.setAttribute(
                "aria-pressed",
                String(
                    button.dataset.bePreviewMode ===
                    (state.previewMode
                        ? "preview"
                        : "edit")
                )
            );
        }

        for (const button of
            container.querySelectorAll(
                "[data-be-preview-device]"
            )) {

            button.setAttribute(
                "aria-pressed",
                String(
                    button.dataset.bePreviewDevice ===
                    state.previewDevice
                )
            );
        }

        if (state.previewMode)
            renderArticlePreview(container);
    }

    function handlePreviewAction(event) {
        if (!(event.target instanceof Element))
            return;

        const button = event.target.closest(
            "[data-be-preview-mode], " +
            "[data-be-preview-device]"
        );

        if (!button)
            return;

        const container = button.closest(
            "[data-blog-editor]"
        );

        if (!container)
            return;

        event.preventDefault();

        const state = stateFor(container);

        if (state.busy ||
            !initializeBlockEditor(container))
            return;

        if (button.hasAttribute("data-be-preview-mode")) {
            const requested =
                button.dataset.bePreviewMode;

            if (!["edit", "preview"].includes(requested))
                return;

            state.previewMode =
                requested === "preview";

            finishBlockDrag();
        }

        if (button.hasAttribute("data-be-preview-device")) {
            const requested =
                button.dataset.bePreviewDevice;

            if (!["desktop", "mobile"].includes(requested))
                return;

            state.previewDevice = requested;
        }

        // View changes do not modify article data,
        // revision versions or publication state.
        syncPreviewMode(container);
    }

    document.addEventListener(
        "click",
        handlePreviewAction
    );

    function refreshVisiblePreview(event) {
        if (!(event.target instanceof Element))
            return;

        if (!event.target.matches(
            "[data-be-title], " +
            "[data-be-description], " +
            "[data-be-category]"
        )) {
            return;
        }

        const container = event.target.closest(
            "[data-blog-editor]"
        );

        if (container &&
            stateFor(container).previewMode) {

            renderArticlePreview(container);
        }
    }

    document.addEventListener(
        "input",
        refreshVisiblePreview
    );

    document.addEventListener(
        "change",
        refreshVisiblePreview
    );

    // Collapse state is kept in the browser only. It is keyed by
    // the block object and is never part of the saved content.
    const collapsedBlocks = new WeakSet();

    function createBlockRow(container, block, index) {
        const state = stateFor(container);

        const section = makeElement(
            "section",
            "be-block"
        );

        section.dataset.beBlockIndex = String(index);

        section.setAttribute(
            "aria-label",
            `${blockTypes[block.type]} ${index + 1}`
        );

        const header = makeElement(
            "div",
            "be-block-header"
        );

        const label = makeElement(
            "span",
            "be-block-label",
            blockTypes[block.type]
        );

        const actions = makeElement(
            "div",
            "be-block-actions"
        );

        const remove = makeElement(
            "button",
            "be-block-button"
        );

        remove.type = "button";
        remove.dataset.beRemoveBlock = String(index);
        remove.disabled = state.busy;

        remove.setAttribute(
            "aria-label",
            `Fjern ${blockTypes[block.type].toLowerCase()}`
        );

        remove.title = "Fjern indhold";
        remove.appendChild(blockIcon("delete"));

        const handle = makeElement(
            "span",
            "be-block-grip"
        );

        handle.dataset.beDragHandle =
            String(index);

        handle.draggable = !state.busy;

        handle.title =
            "Tr\u00e6k for at flytte indhold";

        handle.setAttribute(
            "aria-hidden",
            "true"
        );

        handle.appendChild(blockIcon("grip"));

        const up = makeBlockControl(
            "up",
            index,
            "Flyt indhold op",
            "up"
        );

        const down = makeBlockControl(
            "down",
            index,
            "Flyt indhold ned",
            "down"
        );

        const copy = makeBlockControl(
            "copy",
            index,
            "Kopi\u00e9r indhold",
            "copy"
        );

        up.disabled =
            state.busy || index === 0;

        down.disabled =
            state.busy ||
            index === state.blocks.length - 1;

        copy.disabled =
            state.busy ||
            state.blocks.length >=
                builderLimits(container).blocks;

        const toggle = makeElement(
            "button",
            "be-block-button"
        );

        toggle.classList.add("be-block-toggle");
        toggle.type = "button";
        toggle.dataset.beToggleBlock = String(index);

        toggle.dataset.beBlockName =
            blockTypes[block.type].toLowerCase();

        toggle.disabled = state.busy;

        actions.append(
            toggle,
            up,
            down,
            copy,
            remove
        );

        header.append(
            handle,
            label,
            actions
        );

        section.appendChild(header);

        if (block.type === 1) {
            section.appendChild(
                createRichTextEditor(
                    container,
                    block,
                    index
                )
            );
        } else if (block.type === 2) {
            section.appendChild(
                createHeadingEditor(
                    container,
                    block,
                    index
                )
            );
        } else if (
            block.type === 3 ||
            block.type === 4
        ) {
            section.appendChild(
                createImageLayoutEditor(
                    container,
                    block,
                    index
                )
            );
        } else if (block.type === 5) {
            section.appendChild(
                createGalleryLayoutEditor(container, block)
            );
        } else if (
            block.type === 6 ||
            block.type === 7
        ) {
            section.appendChild(
                createReferenceEditor(
                    container,
                    block,
                    index
                )
            );
        } else if (block.type === 8) {
            section.appendChild(
                createHighlightEditor(
                    container,
                    block,
                    index
                )
            );
        } else if (block.type === 9) {
            section.appendChild(
                createTableEditor(
                    container,
                    block
                )
            );
        } else if (block.type === 10) {
            section.appendChild(
                createSourcesEditor(
                    container,
                    block
                )
            );
        } else if (block.type === 11) {
            section.appendChild(
                makeElement("hr", "be-block-divider")
            );
        } else {
            // Existing unsupported blocks and formatted
            // paragraphs are retained without conversion.
            section.appendChild(
                makeElement(
                    "div",
                    "be-block-preserved",
                    preservedBlockSummary(block)
                )
            );
        }

        // Everything after the header becomes the collapsible body.
        // It stays in the DOM when collapsed so no content is lost.
        const body = makeElement(
            "div",
            "be-block-body"
        );

        while (header.nextSibling) {
            body.appendChild(header.nextSibling);
        }

        section.appendChild(body);

        applyBlockCollapse(
            section,
            collapsedBlocks.has(block)
        );

        return section;
    }

    function applyBlockCollapse(section, collapsed) {
        const toggle = section.querySelector(
            "[data-be-toggle-block]"
        );

        const body = section.querySelector(
            ":scope > .be-block-body"
        );

        section.classList.toggle(
            "be-block-collapsed",
            collapsed
        );

        if (body)
            body.hidden = collapsed;

        if (!toggle)
            return;

        const name =
            toggle.dataset.beBlockName || "indhold";

        const text = collapsed
            ? `Fold ${name} ud`
            : `Fold ${name} sammen`;

        toggle.textContent = collapsed
            ? "\u25B8"
            : "\u25BE";

        toggle.setAttribute("aria-label", text);
        toggle.title = text;

        toggle.setAttribute(
            "aria-expanded",
            String(!collapsed)
        );
    }

    function createInsertion(container, index) {
        const state = stateFor(container);
        const maximum = builderLimits(container).blocks;

        const insertion = makeElement(
            "div",
            "be-block-insertion"
        );

        insertion.dataset.beDropGap =
            String(index);

        // Between blocks this element is only an invisible
        // drop target. The add control exists only at the end.
        if (index < state.blocks.length)
            return insertion;

        const add = makeElement(
            "button",
            "be-block-add",
            "+ Tilf\u00f8j indhold"
        );

        add.type = "button";
        add.dataset.beAddAt = String(index);

        add.disabled =
            state.busy ||
            state.blocks.length >= maximum;

        add.setAttribute(
            "aria-label",
            index === state.blocks.length
                ? "Tilf\u00f8j indhold nederst"
                : `Tilf\u00f8j indhold f\u00f8r blok ${index + 1}`
        );

        add.setAttribute(
            "aria-expanded",
            String(state.pickerIndex === index)
        );

        insertion.appendChild(add);

        if (state.pickerIndex === index) {
            const picker = makeElement(
                "div",
                "be-block-picker"
            );

            picker.setAttribute("role", "group");

            picker.setAttribute(
                "aria-label",
                "V\u00e6lg indholdstype"
            );

            for (const type of availableBlockTypes) {
                const button = makeElement(
                    "button",
                    "be-block-button"
                );

                button.type = "button";

                button.dataset.beInsertType =
                    String(type);

                button.dataset.beInsertAt =
                    String(index);

                button.disabled = state.busy;

                button.append(
                    blockIcon(type),
                    makeElement(
                        "span",
                        "",
                        blockTypes[type]
                    )
                );

                picker.appendChild(button);
            }

            insertion.appendChild(picker);
        }

        return insertion;
    }

    function renderBlocks(container) {
        const state = stateFor(container);

        if (!state.builderReady ||
            !Array.isArray(state.blocks))
            return;

        releaseUnusedImagePreviews(container);

        disposeReferencePickers(container);

        const list = find(
            container,
            "[data-be-block-list]"
        );

        const fragment =
            document.createDocumentFragment();

        if (state.blocks.length === 0) {
            fragment.appendChild(
                makeElement(
                    "p",
                    "be-block-empty",
                    "Her begynder dit blogindl\u00e6g. Tilf\u00f8j en tekst eller en overskrift."
                )
            );
        }

        for (let i = 0; i < state.blocks.length; i++) {
            fragment.appendChild(
                createInsertion(container, i)
            );

            fragment.appendChild(
                createBlockRow(
                    container,
                    state.blocks[i],
                    i
                )
            );
        }

        fragment.appendChild(
            createInsertion(
                container,
                state.blocks.length
            )
        );

        list.replaceChildren(fragment);

        syncPreviewMode(container);
        restoreReferenceSelections(container);

        if (state.blocks.length >=
            builderLimits(container).blocks) {

            builderNotice(
                container,
                "Der kan ikke tilf\u00f8jes flere indholdsblokke."
            );
        }
    }

    function initializeBlockEditor(container) {
        const state = stateFor(container);
        const builder = builderElement(container);

        if (state.builderReady)
            return true;

        if (state.builderFailed || !builder)
            return false;

        try {
            const seed = find(
                container,
                "[data-be-block-seed]"
            );

            const limits = builderLimits(container);

            if (!seed ||
                !Number.isSafeInteger(limits.blocks) ||
                limits.blocks <= 0 ||
                !Number.isSafeInteger(limits.text) ||
                limits.text <= 0 ||
                !Number.isSafeInteger(limits.heading) ||
                limits.heading <= 0) {

                throw new Error("Invalid builder configuration");
            }

            const blocks = JSON.parse(seed.value);

            if (!Array.isArray(blocks) ||
                blocks.length > limits.blocks ||
                !blocks.every(isSupportedBlockShape)) {

                throw new Error("Invalid stored content");
            }

            const coverSeed = find(
                container,
                "[data-be-cover-seed]"
            );

            if (!coverSeed) {
                throw new Error("Missing cover image state");
            }

            const coverImage = JSON.parse(
                coverSeed.value
            );

            if (coverImage !== null &&
                (
                    !imagePlacementValid(coverImage) ||
                    ![1, 2].includes(coverImage.format)
                )) {

                throw new Error("Invalid cover image state");
            }

            for (const block of blocks) {
                if (!Array.isArray(block.images) ||
                    !block.images.every(imagePlacementValid)) {

                    throw new Error("Invalid image placement state");
                }
            }

            state.coverImage = coverImage;
            state.blocks = blocks;
            state.blockSeed = seed.value;
            state.builderReady = true;

            renderCoverImage(container);
            renderBlocks(container);

            find(
                container,
                "[data-be-builder-loading]"
            ).hidden = true;

            builder.setAttribute(
                "aria-busy",
                "false"
            );

            syncPublication(container);

            return true;
        } catch {
            state.builderReady = false;
            state.builderFailed = true;
            state.blocks = null;

            find(
                container,
                "[data-be-builder-loading]"
            ).hidden = true;

            const message = find(
                container,
                "[data-be-builder-error]"
            );

            message.textContent =
                "Indholdet kunne ikke indl\u00e6ses. Genindl\u00e6s siden, f\u00f8r du forts\u00e6tter.";

            message.hidden = false;

            builder.setAttribute(
                "aria-busy",
                "false"
            );

            find(
                container,
                "[data-be-save]"
            ).disabled = true;

            return false;
        }
    }

    function focusBlock(container, index) {
        const row = find(
            container,
            `[data-be-block-index="${index}"]`
        );

        const control =
            row?.querySelector("[data-be-block-input]") ||
            row?.querySelector("button");

        if (control)
            control.focus();
    }

    function validInsertionIndex(state, index) {
        return Number.isInteger(index) &&
            index >= 0 &&
            index <= state.blocks.length;
    }

    function handleBlockAction(event) {
        if (!(event.target instanceof Element))
            return;

        const container =
            event.target.closest("[data-blog-editor]");

        if (!container)
            return;

        const action = event.target.closest(
            "[data-be-add-at], " +
            "[data-be-insert-type], " +
            "[data-be-remove-block], " +
            "[data-be-block-action], " +
            "[data-be-toggle-block]"
        );

        if (!action)
            return;

        event.preventDefault();

        const state = stateFor(container);

        if (state.busy ||
            !initializeBlockEditor(container))
            return;

        if (action.hasAttribute("data-be-toggle-block")) {
            const index = Number(
                action.dataset.beToggleBlock
            );

            const block = state.blocks[index];

            const section = action.closest(
                "[data-be-block-index]"
            );

            if (!block || !section)
                return;

            const collapse =
                !collapsedBlocks.has(block);

            if (collapse)
                collapsedBlocks.add(block);
            else
                collapsedBlocks.delete(block);

            applyBlockCollapse(section, collapse);

            return;
        }

        if (action.hasAttribute("data-be-block-action")) {
            const index = Number(
                action.dataset.beActionIndex
            );

            const command =
                action.dataset.beBlockAction;

            let destination = null;

            if (command === "up" && index > 0) {
                destination = moveBlockToGap(
                    container,
                    index,
                    index - 1
                );
            } else if (
                command === "down" &&
                index < state.blocks.length - 1
            ) {
                destination = moveBlockToGap(
                    container,
                    index,
                    index + 2
                );
            } else if (command === "copy") {
                destination = duplicateBlock(
                    container,
                    index
                );
            }

            if (destination !== null) {
                focusBlockAction(
                    container,
                    destination,
                    command
                );
            }

            return;
        }

        if (action.hasAttribute("data-be-add-at")) {
            const index = Number(action.dataset.beAddAt);

            if (!validInsertionIndex(state, index))
                return;

            state.pickerIndex =
                state.pickerIndex === index
                    ? null
                    : index;

            renderBlocks(container);

            const nextFocus =
                state.pickerIndex === index
                    ? find(
                        container,
                        `[data-be-insert-at="${index}"]`
                    )
                    : find(
                        container,
                        `[data-be-add-at="${index}"]`
                    );

            nextFocus?.focus();

            return;
        }

        if (action.hasAttribute("data-be-insert-type")) {
            const type = Number(
                action.dataset.beInsertType
            );

            const index = Number(
                action.dataset.beInsertAt
            );

            if (!availableBlockTypes.has(type) ||
                !validInsertionIndex(state, index) ||
                state.blocks.length >=
                    builderLimits(container).blocks) {
                return;
            }

            state.blocks.splice(
                index,
                0,
                newBlock(type)
            );

            state.pickerIndex = null;

            markBlocksDirty(
                container,
                "Indhold tilf\u00f8jet."
            );

            renderBlocks(container);
            focusBlock(container, index);

            return;
        }

        if (action.hasAttribute("data-be-remove-block")) {
            const index = Number(
                action.dataset.beRemoveBlock
            );

            if (!Number.isInteger(index) ||
                index < 0 ||
                index >= state.blocks.length) {
                return;
            }

            if (!window.confirm(
                "Vil du fjerne dette indhold fra blogindl\u00e6gget?"
            )) {
                return;
            }

            state.blocks.splice(index, 1);
            state.pickerIndex = null;

            markBlocksDirty(
                container,
                "Indhold fjernet."
            );

            renderBlocks(container);

            if (state.blocks.length === 0) {
                find(
                    container,
                    `[data-be-add-at="0"]`
                )?.focus();
            } else {
                const target = Math.min(
                    index,
                    state.blocks.length - 1
                );

                if (collapsedBlocks.has(
                    state.blocks[target]
                )) {
                    find(
                        container,
                        `[data-be-toggle-block="${target}"]`
                    )?.focus();
                } else {
                    focusBlock(container, target);
                }
            }
        }
    }

    function initializeCurrentBuilder() {
        const container = editor();

        if (container)
            initializeBlockEditor(container);
    }

    function publicationRequested(container) {
        return find(
            container,
            "[data-be-publish]"
        ).checked;
    }

    function syncPublication(container) {
        const state = stateFor(container);

        const requested =
            publicationRequested(container);

        const currentlyPublished =
            container.dataset.bePublished === "true";

        const button = find(
            container,
            "[data-be-save]"
        );

        const help = find(
            container,
            "[data-be-publication-help]"
        );

        if (requested) {
            help.textContent = currentlyPublished
                ? "Blogindl\u00e6gget forbliver udgivet, n\u00e5r du gemmer."
                : "Blogindl\u00e6gget bliver synligt p\u00e5 hjemmesiden, n\u00e5r du gemmer.";
        } else {
            help.textContent = currentlyPublished
                ? "Blogindl\u00e6gget fjernes fra hjemmesiden og gemmes som kladde, n\u00e5r du gemmer."
                : "Blogindl\u00e6gget gemmes som kladde og kan findes under Administrer kladder.";
        }

        if (!state.busy) {
            button.textContent = requested
                ? "Gem og udgiv"
                : currentlyPublished
                    ? "Gem som kladde"
                    : "Gem kladde";
        }

        button.disabled =
            state.busy ||
            state.creationUncertain ||
            state.saveUncertain ||
            !state.builderReady ||
            state.builderFailed;
    }

    function setBusy(container, state, value) {
        state.busy = value;

        container.setAttribute(
            "aria-busy",
            String(value)
        );

        const form = find(
            container,
            "[data-be-form]"
        );

        for (const control of
            form.querySelectorAll(
                "input, textarea, select, button"
            )) {
            control.disabled = value;
        }

        for (const area of form.querySelectorAll(
            "[data-be-rich-input]"
        )) {
            area.contentEditable =
                value ? "false" : "true";

            area.setAttribute(
                "aria-readonly",
                String(value)
            );
        }

        const button = find(
            container,
            "[data-be-save]"
        );

        if (value) {
            button.textContent = "Gemmer...";
        }

        if (!value &&
            state.builderReady &&
            Array.isArray(state.blocks)) {

            const full =
                state.blocks.length >=
                    builderLimits(container).blocks;

            for (const control of container.querySelectorAll(
                "[data-be-add-at], [data-be-insert-type]"
            )) {
                control.disabled = full;
            }
        }

        if (value) {
            finishBlockDrag();
        }

        syncReferenceControls(container, value);
        syncBlockControls(container);
        syncProfessionalControls(container);
        syncPublication(container);
    }

    async function request(
        container,
        url,
        method,
        body
    ) {
        const headers = new Headers({
            "Accept": "application/json"
        });

        if (method !== "GET") {
            const antiforgery =
                getAntiforgery(container);

            if (!antiforgery) {
                throw new Error(
                    "Sessionen er udl\u00f8bet. Genindl\u00e6s siden."
                );
            }

            headers.set(
                antiforgery.header,
                antiforgery.token
            );

            headers.set(
                "Content-Type",
                "application/json"
            );
        }

        const controller =
            new AbortController();

        const timeout = setTimeout(
            () => controller.abort(),
            30000
        );

        try {
            const response = await fetch(url, {
                method,
                credentials: "same-origin",
                cache: "no-store",
                redirect: "error",
                headers,
                signal: controller.signal,
                body: body === undefined
                    ? undefined
                    : JSON.stringify(body)
            });

            const contentType =
                response.headers.get(
                    "content-type"
                ) || "";

            let result = null;

            if (contentType.includes("json")) {
                result = await response.json();
            }

            if (!response.ok) {
                const code = result?.code;

                let message =
                    "Blogindl\u00e6gget kunne ikke gemmes.";

                if (response.status === 401 ||
                    response.status === 403) {

                    message =
                        "Du har ikke adgang, eller din session er udl\u00f8bet.";
                } else if (response.status === 409) {
                    message =
                        "Blogindl\u00e6gget er blevet \u00e6ndret. Genindl\u00e6s siden f\u00f8r du gemmer igen.";
                } else if (response.status === 404) {
                    message =
                        "Blogindl\u00e6gget findes ikke l\u00e6ngere.";
                } else if (response.status === 429) {
                    message =
                        "For mange foresp\u00f8rgsler. Pr\u00f8v igen om lidt.";
                } else if (
                    code === "invalid_antiforgery"
                ) {
                    message =
                        "Sessionen er udl\u00f8bet. Genindl\u00e6s siden.";
                } else if (
                    response.status === 400
                ) {
                    message =
                        "Kontroll\u00e9r oplysningerne og pr\u00f8v igen.";
                }

                if (code === "media_not_ready") {
                    message =
                        "Billederne kan endnu ikke udgives. Gem blogindl\u00e6gget som kladde.";
                }

                if (response.status === 400 &&
                    result?.errors &&
                    typeof result.errors === "object") {

                    const fields = Object.keys(
                        result.errors
                    ).map(key => key.toLowerCase());

                    const hints = [];

                    if (fields.includes("title")) {
                        hints.push(
                            "Kontroll\u00e9r titlen."
                        );
                    }

                    if (fields.includes("shortdescription")) {
                        hints.push(
                            "Kontroll\u00e9r den korte beskrivelse."
                        );
                    }

                    if (fields.includes("categoryid")) {
                        hints.push(
                            "V\u00e6lg en gyldig blogkategori."
                        );
                    }

                    if (fields.some(
                        key => key.startsWith("blocks")
                    )) {
                        hints.push(
                            "Kontroll\u00e9r blogindl\u00e6ggets indhold."
                        );
                    }

                    if (fields.some(
                        key => key.startsWith("coverimage")
                    )) {
                        hints.push(
                            "Kontroll\u00e9r forsidebilledet."
                        );
                    }

                    if (hints.length > 0) {
                        message = hints.join(" ");
                    }
                }

                const failure = new Error(message);

                failure.httpStatus =
                    response.status;

                failure.code =
                    typeof code === "string"
                        ? code
                        : null;

                throw failure;
            }

            if (!result ||
                typeof result !== "object") {
                throw new Error(
                    "Svaret fra serveren kunne ikke bekr\u00e6ftes."
                );
            }

            return result;
        } finally {
            clearTimeout(timeout);
        }
    }

    function validateSaveResponse(result) {
        if (!result ||
            !Number.isSafeInteger(result.id) ||
            result.id <= 0 ||
            typeof result.version !== "string" ||
            !result.version ||
            result.version.length > 128) {

            throw new Error(
                "Det gemte blogindl\u00e6g kunne ikke bekr\u00e6ftes."
            );
        }

        return result;
    }

    async function loadBaseline(container, state) {
        const result = await request(
            container,
            root + "/" + String(state.id),
            "GET"
        );

        if (result.id !== state.id ||
            !result.draft ||
            !Array.isArray(result.draft.blocks) ||
            typeof result.draft.version !== "string") {

            throw new Error(
                "Blogindl\u00e6gget kunne ikke indl\u00e6ses."
            );
        }

        const displayedVersion = find(
            container,
            "[data-be-version]"
        ).value;

        // Never overwrite a newer revision using data
        // originally displayed from an older revision.
        if (displayedVersion !==
            result.draft.version) {

            throw new Error(
                "Blogindl\u00e6gget er blevet \u00e6ndret. Genindl\u00e6s siden."
            );
        }

        return result.draft;
    }

    function validateRichTextBlocks(container, state) {
        const limits = builderLimits(container);

        for (let i = 0; i < state.blocks.length; i++) {
            const block = state.blocks[i];

            if (![1, 4, 8].includes(block.type))
                continue;

            const paragraphs =
                block.content.paragraphs;

            if (paragraphs.length > limits.paragraphs) {
                throw new Error(
                    `Tekstblok ${i + 1} har for mange afsnit. Opdel teksten i flere blokke.`
                );
            }

            for (const paragraph of paragraphs) {
                if (paragraph.runs.length > limits.runs ||
                    paragraph.runs.some(
                        run => run.text.length > limits.text
                    )) {

                    throw new Error(
                        `Tekstblok ${i + 1} er for lang eller indeholder for meget formatering.`
                    );
                }
            }
        }
    }

    async function save(container) {
        const state = stateFor(container);

        if (state.busy ||
            state.imageBusy ||
            state.creationUncertain ||
            state.saveUncertain ||
            !initializeBlockEditor(container)) {
            return;
        }

        error(container);

        let fields;

        try {
            fields = readFields(container);

            validateRichTextBlocks(
                container,
                state
            );

            validateProfessionalBlocks(
                container,
                state,
                publicationRequested(container)
            );
        } catch (failure) {
            error(container, failure.message);
            return;
        }

        const publishing =
            publicationRequested(container);

        const placements = allImagePlacements(state);

        if (placements.length >
            builderLimits(container).images ||
            !placements.every(imagePlacementValid)) {

            error(
                container,
                "Et eller flere billeder er ugyldige."
            );

            return;
        }

        if (publishing &&
            placements.some(image =>
                !image.imageAlt.trim()
            )) {

            error(
                container,
                "Udfyld billedbeskrivelsen p\u00e5 alle billeder f\u00f8r udgivelse."
            );

            return;
        }

        const wasPublished =
            container.dataset.bePublished === "true";

        const creating = state.id === 0;

        if (!getAntiforgery(container)) {
            error(
                container,
                "Sessionen er udl\u00f8bet. Genindl\u00e6s siden."
            );

            return;
        }

        if (publishing &&
            (!fields.title ||
             !fields.shortDescription ||
             fields.categoryId === null)) {

            error(
                container,
                "Udfyld titel, kort beskrivelse og blogkategori f\u00f8r udgivelse."
            );

            return;
        }

        if (wasPublished && !publishing) {
            if (!window.confirm(
                "Vil du fjerne blogindl\u00e6gget fra hjemmesiden og gemme det som kladde?"
            )) {
                return;
            }
        }

        setBusy(container, state, true);

        status(
            container,
            publishing
                ? "Gemmer og udgiver..."
                : "Gemmer kladde..."
        );

        let mutationAttempted = false;

        try {
            if (!state.baseline) {
                if (creating) {
                    state.baseline = {
                        version: null,
                        title: "",
                        shortDescription: "",
                        categoryId: null,
                        seoTitle: null,
                        seoDescription: null,
                        coverImage: null,
                        blocks: []
                    };
                } else {
                    state.baseline =
                        await loadBaseline(
                            container,
                            state
                        );
                }
            }

            // The builder owns the current block state.
            // The baseline retains existing cover images
            // and other non-editable article properties.
            //
            // Snapshot the blocks for this save without
            // exposing mutable editor state to the request.
            const draft = {
                ...state.baseline,
                ...fields,

                coverImage: state.coverImage
                    ? JSON.parse(
                        JSON.stringify(state.coverImage)
                    )
                    : null,

                blocks: JSON.parse(
                    JSON.stringify(state.blocks)
                ),

                version: creating
                    ? null
                    : find(
                        container,
                        "[data-be-version]"
                    ).value
            };

            if (publishing &&
                draft.blocks.length === 0) {
                throw new Error(
                    "Tilf\u00f8j indhold til blogindl\u00e6gget f\u00f8r udgivelse."
                );
            }

            if (publishing) {
                const incompleteImageIndex =
                    draft.blocks.findIndex(block =>
                        ([3, 4].includes(block.type) &&
                            block.images.length !== 1) ||
                        (block.type === 5 &&
                            block.images.length < 2)
                    );

                if (incompleteImageIndex !== -1) {
                    throw new Error(
                        `Tilf\u00f8j de manglende billeder i indholdsblok ${incompleteImageIndex + 1}, eller gem blogindl\u00e6gget som kladde.`
                    );
                }
            }

            if (publishing) {
                const references =
                    referenceStore(container);

                for (let i = 0; i < draft.blocks.length; i++) {
                    const block = draft.blocks[i];

                    if (![6, 7].includes(block.type))
                        continue;

                    const id = referenceId(block);

                    if (!validReferenceId(id)) {
                        throw new Error(
                            `V\u00e6lg indhold til henvisningen i blok ${i + 1}, eller gem som kladde.`
                        );
                    }

                    if (block.type === 7 &&
                        id === state.id) {

                        throw new Error(
                            "Et blogindl\u00e6g kan ikke henvise til sig selv."
                        );
                    }

                    // Do not reject publication based solely
                    // on a potentially outdated cached status.
                    // Current publication state is checked
                    // inside the backend transaction.
                }
            }

            const payload = {
                articleId: creating
                    ? null
                    : state.id,

                isPublished: publishing,
                draft
            };

            mutationAttempted = true;

            const saved = validateSaveResponse(
                await request(
                    container,
                    root + "/save",
                    "POST",
                    payload
                )
            );

            if (!creating &&
                saved.id !== state.id) {

                throw new Error(
                    "Det gemte blogindl\u00e6g kunne ikke bekr\u00e6ftes."
                );
            }

            state.id = saved.id;

            container.dataset.beId =
                String(saved.id);

            container.dataset.bePublished =
                String(publishing);

            find(
                container,
                "[data-be-version]"
            ).value = saved.version;

            state.baseline = {
                ...draft,
                version: saved.version
            };

            if (state.previewMode)
                renderArticlePreview(container);

            find(
                container,
                "[data-be-status]"
            ).textContent = publishing
                ? "Udgivet"
                : "Kladde";

            state.dirty = false;
            state.creationUncertain = false;
            state.saveUncertain = false;

            if (creating) {
                window.history.replaceState(
                    window.history.state,
                    "",
                    "/admin/blog/" +
                        String(saved.id) +
                        "/rediger"
                );

                const heading =
                    document.getElementById("be-title");

                if (heading) {
                    heading.textContent =
                        "Rediger blogindl\u00e6g";
                }

                document.title =
                    "Rediger blogindl\u00e6g \u2013 Emma Lykke";
            }

            status(
                container,
                publishing
                    ? "Blogindl\u00e6gget er gemt og udgivet."
                    : wasPublished
                        ? "Blogindl\u00e6gget er fjernet fra hjemmesiden og gemt som kladde."
                        : "Kladden er gemt."
            );
        } catch (failure) {
            state.dirty = true;

            status(container, "");

            const uncertain =
                mutationAttempted &&
                (!failure.httpStatus ||
                    failure.httpStatus >= 500);

            if (uncertain) {
                if (creating) {
                    state.creationUncertain = true;

                    error(
                        container,
                        "Gemningen kunne ikke bekr\u00e6ftes. Kontroll\u00e9r Administrer kladder eller blogoversigten, f\u00f8r du opretter igen. Dine indtastninger er bevaret."
                    );
                } else {
                    state.saveUncertain = true;

                    error(
                        container,
                        "Gemningen kunne ikke bekr\u00e6ftes. Kontroll\u00e9r det gemte blogindl\u00e6g, f\u00f8r du forts\u00e6tter. Dine indtastninger er bevaret."
                    );
                }
            } else if (
                mutationAttempted &&
                failure.httpStatus === 409 &&
                ["draft_changed", "conflict"].includes(
                    failure.code
                )
            ) {
                state.saveUncertain = true;

                error(
                    container,
                    "Blogindl\u00e6gget er blevet \u00e6ndret. Genindl\u00e6s siden, f\u00f8r du gemmer igen. Dine indtastninger er bevaret."
                );
            } else {
                error(
                    container,
                    failure.message ||
                        "Blogindl\u00e6gget kunne ikke gemmes."
                );
            }
        } finally {
            setBusy(container, state, false);
        }
    }


    // ---------- Desktop drag-and-drop ----------

    let activeBlockDrag = null;

    function clearBlockDropIndicators(container) {
        for (const element of
            container.querySelectorAll(
                ".be-drop-active, .be-block-dragging"
            )) {

            element.classList.remove(
                "be-drop-active",
                "be-block-dragging"
            );
        }

        container.classList.remove(
            "be-builder-dragging"
        );
    }

    function finishBlockDrag() {
        if (!activeBlockDrag)
            return;

        clearBlockDropIndicators(
            activeBlockDrag.container
        );

        activeBlockDrag = null;
    }

    function getDragGap(event, container) {
        if (!(event.target instanceof Element))
            return null;

        const insertion = event.target.closest(
            "[data-be-drop-gap]"
        );

        if (insertion &&
            container.contains(insertion)) {

            return Number(
                insertion.dataset.beDropGap
            );
        }

        const row = event.target.closest(
            "[data-be-block-index]"
        );

        if (!row || !container.contains(row))
            return null;

        const index = Number(
            row.dataset.beBlockIndex
        );

        const rectangle =
            row.getBoundingClientRect();

        return event.clientY <
            rectangle.top + rectangle.height / 2
                ? index
                : index + 1;
    }

    function getActiveDragPosition() {
        if (!activeBlockDrag)
            return null;

        const container =
            activeBlockDrag.container;

        if (!container.isConnected)
            return null;

        const state = stateFor(container);

        if (state.busy ||
            !state.builderReady ||
            !Array.isArray(state.blocks))
            return null;

        // Identify the object rather than relying
        // on a potentially outdated array index.
        const from = state.blocks.indexOf(
            activeBlockDrag.block
        );

        if (from < 0)
            return null;

        return {
            container,
            state,
            from
        };
    }

    document.addEventListener("dragstart", event => {
        if (!(event.target instanceof Element))
            return;

        const handle = event.target.closest(
            "[data-be-drag-handle]"
        );

        if (!handle)
            return;

        const container = handle.closest(
            "[data-blog-editor]"
        );

        if (!container)
            return;

        const state = stateFor(container);

        const index = Number(
            handle.dataset.beDragHandle
        );

        if (state.busy ||
            !state.builderReady ||
            !Number.isInteger(index) ||
            index < 0 ||
            index >= state.blocks.length ||
            !event.dataTransfer) {

            event.preventDefault();
            return;
        }

        finishBlockDrag();

        activeBlockDrag = {
            container,
            block: state.blocks[index]
        };

        // Never place article text, image IDs,
        // tokens or private data in drag data.
        event.dataTransfer.effectAllowed =
            "move";

        event.dataTransfer.setData(
            "text/plain",
            "emma-blog-block"
        );

        container.classList.add(
            "be-builder-dragging"
        );

        const row = handle.closest(
            "[data-be-block-index]"
        );

        if (row) {
            // Use the whole content block as
            // the browser's drag preview.
            event.dataTransfer.setDragImage(
                row,
                Math.min(24, row.offsetWidth),
                20
            );

            row.classList.add(
                "be-block-dragging"
            );
        }
    });

    document.addEventListener("dragover", event => {
        const drag = getActiveDragPosition();

        if (!drag)
            return;

        if (!(event.target instanceof Element) ||
            !drag.container.contains(event.target))
            return;

        const gap = getDragGap(
            event,
            drag.container
        );

        if (!validInsertionIndex(
            drag.state,
            gap
        )) {
            return;
        }

        event.preventDefault();

        if (event.dataTransfer) {
            event.dataTransfer.dropEffect =
                gap === drag.from ||
                gap === drag.from + 1
                    ? "none"
                    : "move";
        }

        for (const element of
            drag.container.querySelectorAll(
                ".be-drop-active"
            )) {

            element.classList.remove(
                "be-drop-active"
            );
        }

        if (gap === drag.from ||
            gap === drag.from + 1)
            return;

        const indicator = find(
            drag.container,
            `[data-be-drop-gap="${gap}"]`
        );

        indicator?.classList.add(
            "be-drop-active"
        );
    }, true);

    document.addEventListener("drop", event => {
        const drag = getActiveDragPosition();

        if (!drag) {
            finishBlockDrag();
            return;
        }

        if (!(event.target instanceof Element) ||
            !drag.container.contains(event.target)) {

            // Prevent the block's drag payload from
            // being inserted into another text field.
            event.preventDefault();
            finishBlockDrag();
            return;
        }

        const gap = getDragGap(
            event,
            drag.container
        );

        // Capture internal block drops before the
        // rich-text editor handles ordinary text drops.
        event.preventDefault();
        event.stopPropagation();

        finishBlockDrag();

        if (!validInsertionIndex(
            drag.state,
            gap
        )) {
            return;
        }

        const destination = moveBlockToGap(
            drag.container,
            drag.from,
            gap
        );

        if (destination !== null) {
            focusBlockAction(
                drag.container,
                destination,
                "up"
            );
        }
    }, true);

    document.addEventListener(
        "dragend",
        finishBlockDrag,
        true
    );

    window.addEventListener(
        "pagehide",
        finishBlockDrag
    );

    document.addEventListener(
        "click",
        handleBlockAction
    );

    // Keep an inserted block picker keyboard accessible.
    document.addEventListener("keydown", event => {
        if (event.key !== "Escape" ||
            !(event.target instanceof Element))
            return;

        const insertion = event.target.closest(
            ".be-block-insertion"
        );

        const container = insertion?.closest(
            "[data-blog-editor]"
        );

        if (!container)
            return;

        const state = stateFor(container);

        if (state.busy ||
            state.pickerIndex === null)
            return;

        event.preventDefault();

        const index = state.pickerIndex;

        state.pickerIndex = null;

        renderBlocks(container);

        find(
            container,
            `[data-be-add-at="${index}"]`
        )?.focus();
    });

    function startBuilderInitialization() {
        initializeCurrentBuilder();

        // Handle server-rendered pages introduced through
        // Blazor enhanced navigation.
        //
        // A WeakMap prevents repeated initialization of
        // the same editor while the owner is writing.
        const observer = new MutationObserver(() => {
            initializeCurrentBuilder();
        });

        observer.observe(
            document.body,
            {
                childList: true,
                subtree: true
            }
        );

        if (window.Blazor &&
            typeof window.Blazor.addEventListener === "function") {

            window.Blazor.addEventListener(
                "enhancedload",
                initializeCurrentBuilder
            );
        }
    }

    if (document.readyState === "loading") {
        document.addEventListener(
            "DOMContentLoaded",
            startBuilderInitialization,
            { once: true }
        );
    } else {
        startBuilderInitialization();
    }

    document.addEventListener("submit", event => {
        if (!(event.target instanceof Element) ||
            !event.target.matches("[data-be-form]")) {

            return;
        }

        const container =
            event.target.closest("[data-blog-editor]");

        if (!container)
            return;

        event.preventDefault();

        save(container);
    });

    function markDirty(event) {
        if (!(event.target instanceof Element))
            return;

        if (event.target.matches(
            "[data-be-reference-search]"
        )) {
            return;
        }

        const form = event.target.closest(
            "[data-be-form]"
        );

        if (!form)
            return;

        const container = form.closest(
            "[data-blog-editor]"
        );

        if (!container)
            return;

        const state = stateFor(container);

        if (!state.busy) {
            state.dirty = true;

            if (event.target.matches(
                "[data-be-publish]"
            )) {
                syncPublication(container);
            }

            status(
                container,
                "Ikke-gemte \u00e6ndringer"
            );
        }
    }

    document.addEventListener(
        "input",
        markDirty
    );

    document.addEventListener(
        "change",
        markDirty
    );

    // Warn before leaving an editor with unsaved changes.
    window.addEventListener("beforeunload", event => {
        const container = editor();

        if (!container)
            return;

        const state = states.get(container);

        if (!state ||
            (!state.dirty && !state.busy))
            return;

        event.preventDefault();
        event.returnValue = "";
    });

    // Handle ordinary links before Blazor enhanced
    // navigation can discard unsaved editor state.
    document.addEventListener("click", event => {
        if (!(event.target instanceof Element))
            return;

        const container = editor();

        if (!container)
            return;

        const state = states.get(container);

        if (!state ||
            (!state.dirty && !state.busy))
            return;

        const link = event.target.closest("a[href]");

        if (!link ||
            link.target === "_blank" ||
            link.hasAttribute("download"))
            return;

        const destination = new URL(
            link.href,
            window.location.href
        );

        if (destination.origin ===
                window.location.origin &&
            destination.pathname ===
                window.location.pathname &&
            destination.search ===
                window.location.search &&
            destination.hash)
            return;

        if (state.busy) {
            event.preventDefault();
            event.stopImmediatePropagation();

            status(
                container,
                "Vent, mens kladden gemmes."
            );

            return;
        }

        if (!window.confirm(
            "Vil du forlade siden uden at gemme dine \u00e6ndringer?"
        )) {
            event.preventDefault();
            event.stopImmediatePropagation();

            return;
        }

        state.dirty = false;
    }, true);
    function disposeImageState(container) {
        const state = states.get(container);

        if (!state)
            return;

        state.imageController?.abort();

        for (const entry of state.imagePreviews.values()) {
            if (entry.url)
                URL.revokeObjectURL(entry.url);
        }

        state.imagePreviews.clear();
    }

    let imageEditorContainer = null;

    function trackImageEditor() {
        const current = editor();

        if (imageEditorContainer &&
            imageEditorContainer !== current) {

            disposeImageState(
                imageEditorContainer
            );
        }

        imageEditorContainer = current;
    }

    const imageEditorObserver =
        new MutationObserver(trackImageEditor);

    imageEditorObserver.observe(
        document.documentElement,
        { childList: true, subtree: true }
    );

    window.addEventListener("pagehide", event => {
        if (!event.persisted && imageEditorContainer)
            disposeImageState(imageEditorContainer);
    });

    trackImageEditor();

})();
