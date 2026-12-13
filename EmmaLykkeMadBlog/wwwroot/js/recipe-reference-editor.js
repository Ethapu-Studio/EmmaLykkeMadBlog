(() => {
    "use strict";

    const MAX_ROWS = 5;
    const SEARCH_DELAY = 400;
    const editors = new WeakMap();

    const rowSelector = "[data-reference-row]";

    function field(row, name) {
        return row.querySelector(
            `[data-reference-field="${name}"]`
        );
    }

    function value(row, name) {
        return field(row, name)?.value.trim() || "";
    }

    function rows(state) {
        return Array.from(
            state.container.querySelectorAll(rowSelector)
        );
    }

    function active(row) {
        return [
            "Kind",
            "RecipeId",
            "ArticleId",
            "Url",
            "Title",
            "DurationMinutes"
        ].some(name => value(row, name) !== "");
    }

    function internalKind(kind) {
        return kind === "recipe" || kind === "article";
    }

    function idField(kind) {
        return kind === "article" ? "ArticleId" : "RecipeId";
    }

    function validId(id) {
        return /^[1-9]\d*$/.test(String(id)) &&
            Number.isSafeInteger(Number(id)) &&
            Number(id) <= 2147483647;
    }

    function selectionId(row) {
        const kind = value(row, "Kind");

        return internalKind(kind)
            ? value(row, idField(kind))
            : "";
    }

    function optionKey(kind, id) {
        return `${kind}:${id}`;
    }

    function selectionKey(row) {
        const kind = value(row, "Kind");
        const id = selectionId(row);

        return internalKind(kind) && validId(id)
            ? optionKey(kind, id)
            : null;
    }

    function complete(row) {
        const kind = value(row, "Kind");

        if (internalKind(kind)) {
            return validId(selectionId(row));
        }

        if (kind !== "external")
            return false;

        const title = value(row, "Title");
        const minutes = value(row, "DurationMinutes");

        if (!title ||
            title.length > 200 ||
            !/^\d+$/.test(minutes) ||
            Number(minutes) < 1 ||
            Number(minutes) > 2880) {
            return false;
        }

        try {
            const url = new URL(value(row, "Url"));

            return url.protocol === "https:" &&
                !url.username &&
                !url.password &&
                url.hostname.includes(".");
        } catch {
            return false;
        }
    }

    function cancelSearch(state, row) {
        const job = state.jobs.get(row);

        if (!job)
            return;

        clearTimeout(job.timer);
        job.controller?.abort();

        state.jobs.delete(row);
    }

    function clearResults(row) {
        const results = row.querySelector(
            "[data-reference-results]"
        );

        results.replaceChildren();
        results.hidden = true;
    }

    function searchStatus(row, text) {
        row.querySelector(
            "[data-reference-search-status]"
        ).textContent = text;
    }

    function clearValidation(row) {
        row.querySelectorAll(
            "[data-reference-validation]"
        ).forEach(element => element.remove());
    }

    function showKind(row) {
        const kind = value(row, "Kind");
        const isArticle = kind === "article";

        row.dataset.referenceKind = kind;

        row.querySelector(
            "[data-reference-recipe]"
        ).hidden = !internalKind(kind);

        row.querySelector(
            "[data-reference-external]"
        ).hidden = kind !== "external";

        row.querySelector(
            "[data-reference-search-label]"
        ).textContent = isArticle
            ? "Søg efter et blogindlæg"
            : "Søg efter en opskrift";

        row.querySelector(
            "[data-reference-search]"
        ).placeholder = isArticle
            ? "Søg efter blogindlæg..."
            : "Søg efter opskrift...";
    }

    function createEmptyRow(state) {
        const row = state.template.cloneNode(true);

        row.classList.remove(
            "rre-dragging",
            "rre-drop-before",
            "rre-drop-after"
        );

        row.querySelectorAll(
            "input, select"
        ).forEach(input => {
            input.value = "";
        });

        row.querySelector(
            "[data-reference-selected]"
        ).replaceChildren();

        clearResults(row);
        searchStatus(row, "");
        clearValidation(row);
        showKind(row);

        return row;
    }

    function synchronize(state) {
        let all = rows(state);

        // A completely empty row must always be last.
        const emptyRows = all.filter(row => !active(row));

        if (emptyRows.length > 0) {
            const keep = emptyRows[0];

            for (const row of emptyRows.slice(1)) {
                cancelSearch(state, row);
                row.remove();
            }

            if (state.container.lastElementChild !== keep) {
                state.container.append(keep);
            }
        }

        all = rows(state);

        if (all.length === 0) {
            state.container.append(
                createEmptyRow(state)
            );
        } else if (
            all.length < MAX_ROWS &&
            all.every(complete)
        ) {
            state.container.append(
                createEmptyRow(state)
            );
        }

        all = rows(state);

        const activeRows = all.filter(active);

        all.forEach((row, index) => {
            row.querySelectorAll(
                "[data-reference-field]"
            ).forEach(input => {
                const name =
                    input.dataset.referenceField;

                input.name =
                    `Form.References[${index}].${name}`;
            });

            const isActive = active(row);
            const position = activeRows.indexOf(row);

            row.querySelector(
                "[data-reference-up]"
            ).disabled = !isActive || position <= 0;

            row.querySelector(
                "[data-reference-down]"
            ).disabled = !isActive ||
                position >= activeRows.length - 1;

            row.querySelector(
                "[data-reference-remove]"
            ).disabled = !isActive;

            row.querySelector(
                "[data-reference-drag]"
            ).draggable = isActive;

            row.setAttribute(
                "aria-label",
                `Reference ${index + 1}`
            );
        });

        state.root.querySelector(
            "[data-reference-count]"
        ).textContent =
            `${activeRows.length} af ${MAX_ROWS} referencer`;
    }

    function selectedIds(state, kind) {
        return Array.from(new Set(
            rows(state)
                .filter(row => value(row, "Kind") === kind)
                .map(row => selectionId(row))
                .filter(validId)
        )).slice(0, MAX_ROWS);
    }

    function describeRecipe(option) {
        const label = option.kind === "article"
            ? "Blogindlæg"
            : "Opskrift";

        const duration = option.totalMinutes > 0
            ? ` · ${option.totalMinutes} min.` +
                (option.kind === "article" ? " læsetid" : "")
            : "";

        return label + duration +
            (option.isPublished ? "" : " · Kladde");
    }

    function renderSelected(state, row) {
        const selected = row.querySelector(
            "[data-reference-selected]"
        );

        selected.replaceChildren();

        const key = selectionKey(row);

        if (!key)
            return;

        const option = state.options.get(key);

        if (!option) {
            selected.textContent =
                state.selectionMessages.get(key) ||
                "Valgt reference – oplysninger hentes.";
            return;
        }

        const title = document.createElement("strong");
        title.textContent = option.title;

        const detail = document.createElement("small");
        detail.textContent = describeRecipe(option);

        selected.append(title, detail);
    }

    function validOption(option) {
        return option &&
            internalKind(option.kind) &&
            Number.isInteger(option.id) &&
            validId(option.id) &&
            typeof option.title === "string" &&
            option.title.length <= 200 &&
            typeof option.slug === "string" &&
            option.slug.length <= 200 &&
            Number.isSafeInteger(option.totalMinutes) &&
            option.totalMinutes >= 0 &&
            typeof option.isPublished === "boolean";
    }

    async function fetchOptions(state, kind, search, signal) {
        if (!internalKind(kind))
            throw new Error("Invalid reference kind");

        const isArticle = kind === "article";

        const url = new URL(
            isArticle
                ? "/admin/blog-data/references/search"
                : "/admin/recipe-references/search",
            window.location.origin
        );

        if (search)
            url.searchParams.set("search", search);

        if (isArticle) {
            url.searchParams.set("kind", "article");
        } else {
            const slug = state.root.dataset.referenceSlug;

            if (slug)
                url.searchParams.set("excludeSlug", slug);
        }

        selectedIds(state, kind).forEach(id => {
            url.searchParams.append("selectedId", id);
        });

        const response = await fetch(url, {
            method: "GET",
            credentials: "same-origin",
            redirect: "error",
            cache: "no-store",
            headers: {
                "Accept": "application/json"
            },
            signal
        });

        if (!response.ok)
            throw new Error(`Search failed: ${response.status}`);

        const data = await response.json();

        let items;

        if (isArticle) {
            if (!data ||
                !Array.isArray(data.selected) ||
                !Array.isArray(data.matches)) {

                throw new Error("Invalid article search response");
            }

            items = [...data.selected, ...data.matches];
        } else {
            if (!Array.isArray(data))
                throw new Error("Invalid recipe search response");

            items = data;
        }

        const unique = new Map();

        for (const item of items) {
            if (!item || typeof item !== "object")
                continue;

            const option = {
                kind,
                id: item.id,
                title: item.title,
                slug: item.slug,
                totalMinutes: isArticle
                    ? item.durationMinutes
                    : item.totalMinutes,
                isPublished: item.isPublished
            };

            if (validOption(option)) {
                unique.set(
                    optionKey(kind, option.id),
                    option
                );
            }
        }

        return Array.from(unique.values());
    }

    function rememberOptions(state, options) {
        for (const option of options) {
            const key = optionKey(option.kind, option.id);

            state.options.set(key, option);
            state.selectionMessages.delete(key);
        }

        if (state.options.size > 200) {
            const keep = new Set(
                rows(state)
                    .map(selectionKey)
                    .filter(Boolean)
            );

            options.forEach(option =>
                keep.add(optionKey(option.kind, option.id))
            );

            for (const key of state.options.keys()) {
                if (!keep.has(key))
                    state.options.delete(key);
            }
        }

        const selected = new Set(
            rows(state)
                .map(selectionKey)
                .filter(Boolean)
        );

        for (const key of state.selectionMessages.keys()) {
            if (!selected.has(key))
                state.selectionMessages.delete(key);
        }

        rows(state).forEach(row =>
            renderSelected(state, row)
        );
    }

    function renderResults(state, row, options) {
        const kind = value(row, "Kind");

        const used = new Set(
            selectedIds(state, kind)
        );

        used.delete(selectionId(row));

        const search = row.querySelector(
            "[data-reference-search]"
        ).value.trim().toLocaleLowerCase("da-DK");

        const results = row.querySelector(
            "[data-reference-results]"
        );

        results.replaceChildren();

        const available = options.filter(option =>
            option.kind === kind &&
            !used.has(String(option.id)) &&
            (
                !search ||
                option.title
                    .toLocaleLowerCase("da-DK")
                    .includes(search)
            )
        );

        for (const option of available) {
            const button =
                document.createElement("button");

            button.type = "button";
            button.dataset.referenceChoose =
                String(option.id);

            button.dataset.referenceChooseKind =
                option.kind;

            const title =
                document.createElement("span");

            title.textContent = option.title;

            const detail =
                document.createElement("small");

            detail.textContent =
                describeRecipe(option);

            button.append(title, detail);
            results.append(button);
        }

        results.hidden = available.length === 0;

        searchStatus(
            row,
            available.length === 0
                ? kind === "article"
                    ? "Ingen blogindlæg fundet."
                    : "Ingen opskrifter fundet."
                : ""
        );
    }

    function queueSearch(state, row, immediate = false) {
        cancelSearch(state, row);
        clearResults(row);

        const kind = value(row, "Kind");

        if (!internalKind(kind))
            return;

        const input = row.querySelector(
            "[data-reference-search]"
        );

        const search = input.value.trim();

        const job = {
            timer: null,
            controller: null
        };

        state.jobs.set(row, job);

        searchStatus(row, "Søger...");

        job.timer = setTimeout(async () => {
            job.controller = new AbortController();

            try {
                const options = await fetchOptions(
                    state,
                    kind,
                    search,
                    job.controller.signal
                );

                if (
                    state.jobs.get(row) !== job ||
                    !row.isConnected ||
                    !state.root.isConnected ||
                    value(row, "Kind") !== kind ||
                    input.value.trim() !== search
                ) {
                    return;
                }

                rememberOptions(state, options);
                renderResults(state, row, options);

            } catch (error) {
                if (
                    error.name !== "AbortError" &&
                    state.jobs.get(row) === job &&
                    row.isConnected &&
                    value(row, "Kind") === kind
                ) {
                    searchStatus(
                        row,
                        kind === "article"
                            ? "Blogindlæg kunne ikke hentes. Prøv igen."
                            : "Opskrifter kunne ikke hentes. Prøv igen."
                    );
                }
            } finally {
                if (state.jobs.get(row) === job) {
                    state.jobs.delete(row);
                }
            }
        }, immediate ? 0 : SEARCH_DELAY);
    }

    async function restoreSelected(state) {
        rows(state).forEach(row =>
            renderSelected(state, row)
        );

        async function restoreKind(kind) {
            const ids = selectedIds(state, kind);

            if (ids.length === 0)
                return;

            const requested = new Set(ids);

            function showMissing(message) {
                for (const row of rows(state)) {
                    const id = selectionId(row);
                    const key = selectionKey(row);

                    if (value(row, "Kind") !== kind ||
                        !requested.has(id) ||
                        !key ||
                        state.options.has(key)) {

                        continue;
                    }

                    state.selectionMessages.set(key, message);
                    renderSelected(state, row);
                }
            }

            try {
                const options = await fetchOptions(
                    state,
                    kind,
                    "",
                    state.restoreController.signal
                );

                if (!state.root.isConnected)
                    return;

                rememberOptions(state, options);

                showMissing(
                    kind === "article"
                        ? "Det valgte blogindlæg findes ikke længere."
                        : "Den valgte opskrift findes ikke længere."
                );

            } catch (error) {
                if (error.name === "AbortError" ||
                    !state.root.isConnected) {

                    return;
                }

                showMissing(
                    "Valgt reference – kunne ikke hente oplysninger."
                );
            }
        }

        await Promise.all([
            restoreKind("recipe"),
            restoreKind("article")
        ]);
    }

    function resetKind(state, row) {
        cancelSearch(state, row);

        for (const name of [
            "RecipeId",
            "ArticleId",
            "Url",
            "Title",
            "DurationMinutes"
        ]) {
            field(row, name).value = "";
        }

        row.querySelector(
            "[data-reference-search]"
        ).value = "";

        row.querySelector(
            "[data-reference-selected]"
        ).replaceChildren();

        clearResults(row);
        clearValidation(row);
        searchStatus(row, "");

        showKind(row);
        synchronize(state);

        if (internalKind(value(row, "Kind"))) {
            row.querySelector(
                "[data-reference-search]"
            ).focus();

        } else if (value(row, "Kind") === "external") {
            field(row, "Url").focus();
        }
    }

    function chooseRecipe(state, row, id, resultKind) {
        const kind = value(row, "Kind");

        if (!internalKind(kind) ||
            resultKind !== kind ||
            !validId(id)) {

            return;
        }

        const key = optionKey(kind, id);
        const option = state.options.get(key);

        if (!option)
            return;

        const duplicate = rows(state).some(other =>
            other !== row &&
            selectionKey(other) === key
        );

        if (duplicate) {
            searchStatus(
                row,
                kind === "article"
                    ? "Blogindlægget er allerede valgt."
                    : "Opskriften er allerede valgt."
            );
            return;
        }

        cancelSearch(state, row);

        field(row, "RecipeId").value = "";
        field(row, "ArticleId").value = "";

        field(row, idField(kind)).value = id;

        row.querySelector(
            "[data-reference-search]"
        ).value = "";

        clearResults(row);
        clearValidation(row);
        searchStatus(row, "");

        renderSelected(state, row);
        synchronize(state);

        row.querySelector(
            "[data-reference-search]"
        ).focus();
    }

    function moveRow(state, row, direction) {
        const all = rows(state).filter(active);
        const index = all.indexOf(row);
        const target = all[index + direction];

        if (!target)
            return;

        if (direction < 0) {
            state.container.insertBefore(row, target);
        } else {
            state.container.insertBefore(
                row,
                target.nextElementSibling
            );
        }

        synchronize(state);

        const preferred = row.querySelector(
            direction < 0
                ? "[data-reference-up]"
                : "[data-reference-down]"
        );

        const alternative = row.querySelector(
            direction < 0
                ? "[data-reference-down]"
                : "[data-reference-up]"
        );

        if (!preferred.disabled) {
            preferred.focus();
        } else {
            alternative.focus();
        }
    }

    function clearDrag(state) {
        rows(state).forEach(row =>
            row.classList.remove(
                "rre-dragging",
                "rre-drop-before",
                "rre-drop-after"
            )
        );

        state.dragged = null;
    }

    function initialize(root) {
        if (editors.has(root))
            return;

        const container = root.querySelector(
            "[data-reference-rows]"
        );

        const first = container?.querySelector(
            rowSelector
        );

        if (!container || !first)
            return;

        const state = {
            root,
            container,
            template: first.cloneNode(true),
            options: new Map(),
            selectionMessages: new Map(),
            jobs: new Map(),
            dragged: null,
            restoreController: new AbortController()
        };

        editors.set(root, state);

        rows(state).forEach(showKind);
        synchronize(state);
        restoreSelected(state);

        root.addEventListener("change", event => {
            const row = event.target.closest(rowSelector);

            if (!row)
                return;

            if (event.target.matches(
                '[data-reference-field="Kind"]'
            )) {
                resetKind(state, row);
            } else {
                synchronize(state);
            }
        });

        root.addEventListener("input", event => {
            const row = event.target.closest(rowSelector);

            if (!row)
                return;

            if (event.target.matches(
                "[data-reference-search]"
            )) {
                queueSearch(state, row);
                return;
            }

            if (event.target.matches(
                "[data-reference-field]"
            )) {
                synchronize(state);
            }
        });

        root.addEventListener("focusin", event => {
            if (!event.target.matches(
                "[data-reference-search]"
            )) {
                return;
            }

            const row = event.target.closest(rowSelector);

            if (!row)
                return;

            if (!selectionId(row) ||
                event.target.value.trim()) {

                queueSearch(state, row);
            }
        });

        root.addEventListener("keydown", event => {
            if (!event.target.matches(
                "[data-reference-search]"
            )) {
                return;
            }

            const row = event.target.closest(rowSelector);

            if (event.key === "Enter") {
                event.preventDefault();
                queueSearch(state, row, true);
            }

            if (event.key === "Escape") {
                event.preventDefault();

                cancelSearch(state, row);
                clearResults(row);
                searchStatus(row, "");
            }

            if (event.key === "ArrowDown") {
                const firstResult = row.querySelector(
                    "[data-reference-results]:not([hidden]) button"
                );

                if (firstResult) {
                    event.preventDefault();
                    firstResult.focus();
                }
            }
        });

        root.addEventListener("click", event => {
            const button = event.target.closest("button");
            const row = button?.closest(rowSelector);

            if (!button || !row)
                return;

            if (button.hasAttribute(
                "data-reference-choose"
            )) {
                chooseRecipe(
                    state,
                    row,
                    button.dataset.referenceChoose,
                    button.dataset.referenceChooseKind
                );
            } else if (button.hasAttribute(
                "data-reference-remove"
            )) {
                cancelSearch(state, row);
                row.remove();
                synchronize(state);
            } else if (button.hasAttribute(
                "data-reference-up"
            )) {
                moveRow(state, row, -1);
            } else if (button.hasAttribute(
                "data-reference-down"
            )) {
                moveRow(state, row, 1);
            }
        });

        root.addEventListener("dragstart", event => {
            const handle = event.target.closest(
                "[data-reference-drag]"
            );

            const row = handle?.closest(rowSelector);

            if (!row || !active(row)) {
                event.preventDefault();
                return;
            }

            clearDrag(state);

            state.dragged = row;
            row.classList.add("rre-dragging");

            event.dataTransfer.effectAllowed = "move";

            event.dataTransfer.setData(
                "text/plain",
                "recipe-reference"
            );
        });

        root.addEventListener("dragover", event => {
            const target = event.target.closest(
                rowSelector
            );

            if (
                !state.dragged ||
                !target ||
                target === state.dragged ||
                !active(target)
            ) {
                return;
            }

            event.preventDefault();
            event.dataTransfer.dropEffect = "move";

            rows(state).forEach(row =>
                row.classList.remove(
                    "rre-drop-before",
                    "rre-drop-after"
                )
            );

            const rect =
                target.getBoundingClientRect();

            const before =
                event.clientY <
                rect.top + rect.height / 2;

            target.classList.add(
                before
                    ? "rre-drop-before"
                    : "rre-drop-after"
            );
        });

        root.addEventListener("drop", event => {
            const target = event.target.closest(
                rowSelector
            );

            if (
                !state.dragged ||
                !target ||
                target === state.dragged ||
                !active(target)
            ) {
                clearDrag(state);
                return;
            }

            event.preventDefault();

            const rect =
                target.getBoundingClientRect();

            const before =
                event.clientY <
                rect.top + rect.height / 2;

            state.container.insertBefore(
                state.dragged,
                before
                    ? target
                    : target.nextElementSibling
            );

            clearDrag(state);
            synchronize(state);
        });

        root.addEventListener("dragend", () => {
            clearDrag(state);
        });

        root.closest("form")?.addEventListener(
            "submit",
            () => {
                if (!root.isConnected)
                    return;

                synchronize(state);
            }
        );
    }

    function initializeAll() {
        document.querySelectorAll(
            "[data-reference-editor]"
        ).forEach(initialize);
    }

    if (document.readyState === "loading") {
        document.addEventListener(
            "DOMContentLoaded",
            initializeAll,
            { once: true }
        );
    } else {
        initializeAll();
    }

    document.addEventListener(
        "enhancedload",
        initializeAll
    );

    if (window.Blazor?.addEventListener) {
        window.Blazor.addEventListener(
            "enhancedload",
            initializeAll
        );
    }

    // Support static SSR pages reached through enhanced navigation.
    const observer = new MutationObserver(records => {
        for (const record of records) {
            for (const node of record.removedNodes) {
                if (node.nodeType !== Node.ELEMENT_NODE)
                    continue;

                const removedEditors = [];

                if (node.matches("[data-reference-editor]")) {
                    removedEditors.push(node);
                }

                removedEditors.push(
                    ...node.querySelectorAll(
                        "[data-reference-editor]"
                    )
                );

                for (const root of removedEditors) {
                    if (root.isConnected)
                        continue;

                    const state = editors.get(root);

                    if (!state)
                        continue;

                    state.restoreController.abort();

                    for (const row of state.jobs.keys()) {
                        cancelSearch(state, row);
                    }

                    editors.delete(root);
                }
            }
        }

        initializeAll();
    });

    observer.observe(document.documentElement, {
        childList: true,
        subtree: true
    });
})();
