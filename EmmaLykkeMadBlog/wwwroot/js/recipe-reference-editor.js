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
            "Url",
            "Title",
            "DurationMinutes"
        ].some(name => value(row, name) !== "");
    }

    function complete(row) {
        const kind = value(row, "Kind");

        if (kind === "recipe") {
            return /^[1-9]\d*$/.test(
                value(row, "RecipeId")
            );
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

        row.dataset.referenceKind = kind;

        row.querySelector(
            "[data-reference-recipe]"
        ).hidden = kind !== "recipe";

        row.querySelector(
            "[data-reference-external]"
        ).hidden = kind !== "external";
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

    function selectedIds(state) {
        return Array.from(new Set(
            rows(state)
                .filter(row =>
                    value(row, "Kind") === "recipe")
                .map(row => value(row, "RecipeId"))
                .filter(id => /^[1-9]\d*$/.test(id))
        )).slice(0, MAX_ROWS);
    }

    function describeRecipe(recipe) {
        return `Opskrift · ${recipe.totalMinutes} min` +
            (recipe.isPublished ? "" : " · Kladde");
    }

    function renderSelected(state, row) {
        const id = value(row, "RecipeId");

        const selected = row.querySelector(
            "[data-reference-selected]"
        );

        selected.replaceChildren();

        if (!id)
            return;

        const recipe = state.options.get(id);

        if (!recipe) {
            selected.textContent =
                "Valgt opskrift – oplysninger hentes.";
            return;
        }

        const title = document.createElement("strong");
        title.textContent = recipe.title;

        const detail = document.createElement("small");
        detail.textContent = describeRecipe(recipe);

        selected.append(title, detail);
    }

    function validOption(option) {
        return option &&
            Number.isInteger(option.id) &&
            option.id > 0 &&
            typeof option.title === "string" &&
            typeof option.slug === "string" &&
            Number.isInteger(option.totalMinutes) &&
            typeof option.isPublished === "boolean";
    }

    async function fetchOptions(state, search, signal) {
        const url = new URL(
            "/admin/recipe-references/search",
            window.location.origin
        );

        if (search)
            url.searchParams.set("search", search);

        const slug = state.root.dataset.referenceSlug;

        if (slug) {
            url.searchParams.set(
                "excludeSlug", slug
            );
        }

        selectedIds(state).forEach(id => {
            url.searchParams.append(
                "selectedId", id
            );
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

        if (!response.ok) {
            throw new Error(
                `Search failed: ${response.status}`
            );
        }

        const data = await response.json();

        if (!Array.isArray(data)) {
            throw new Error(
                "Invalid recipe search response"
            );
        }

        return data.filter(validOption);
    }

    function rememberOptions(state, options) {
        for (const option of options) {
            state.options.set(
                String(option.id),
                option
            );
        }

        // Retain selected recipes and recent results only.
        if (state.options.size > 200) {
            const keep = new Set(
                selectedIds(state)
            );

            options.forEach(option =>
                keep.add(String(option.id))
            );

            for (const key of state.options.keys()) {
                if (!keep.has(key)) {
                    state.options.delete(key);
                }
            }
        }

        rows(state).forEach(row =>
            renderSelected(state, row)
        );
    }

    function renderResults(state, row, options) {
        const used = new Set(
            selectedIds(state)
        );

        used.delete(value(row, "RecipeId"));

        const search = row.querySelector(
            "[data-reference-search]"
        ).value.trim().toLocaleLowerCase("da-DK");

        const results = row.querySelector(
            "[data-reference-results]"
        );

        results.replaceChildren();

        const available = options.filter(option =>
            !used.has(String(option.id)) &&
            (
                !search ||
                option.title
                    .toLocaleLowerCase("da-DK")
                    .includes(search)
            )
        );

        for (const recipe of available) {
            const button =
                document.createElement("button");

            button.type = "button";
            button.dataset.referenceChoose =
                String(recipe.id);

            const title =
                document.createElement("span");

            title.textContent = recipe.title;

            const detail =
                document.createElement("small");

            detail.textContent =
                describeRecipe(recipe);

            button.append(title, detail);
            results.append(button);
        }

        results.hidden = available.length === 0;

        searchStatus(
            row,
            available.length === 0
                ? "Ingen opskrifter fundet."
                : ""
        );
    }

    function queueSearch(state, row, immediate = false) {
        cancelSearch(state, row);
        clearResults(row);

        if (value(row, "Kind") !== "recipe")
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
                    search,
                    job.controller.signal
                );

                if (
                    state.jobs.get(row) !== job ||
                    !row.isConnected ||
                    !state.root.isConnected ||
                    value(row, "Kind") !== "recipe" ||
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
                    row.isConnected
                ) {
                    searchStatus(
                        row,
                        "Opskrifter kunne ikke hentes. Prøv igen."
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
        const ids = selectedIds(state);

        if (ids.length === 0)
            return;

        rows(state).forEach(row =>
            renderSelected(state, row)
        );

        try {
            const options = await fetchOptions(
                state,
                "",
                state.restoreController.signal
            );

            if (!state.root.isConnected)
                return;

            rememberOptions(state, options);

            for (const row of rows(state)) {
                const id = value(row, "RecipeId");

                if (id && !state.options.has(id)) {
                    row.querySelector(
                        "[data-reference-selected]"
                    ).textContent =
                        "Den valgte opskrift findes ikke længere.";
                }
            }
        } catch (error) {
            if (error.name === "AbortError")
                return;

            for (const row of rows(state)) {
                const id = value(row, "RecipeId");

                if (id && !state.options.has(id)) {
                    row.querySelector(
                        "[data-reference-selected]"
                    ).textContent =
                        "Valgt opskrift – kunne ikke hente oplysninger.";
                }
            }
        }
    }

    function resetKind(state, row) {
        cancelSearch(state, row);

        for (const name of [
            "RecipeId",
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

        if (value(row, "Kind") === "recipe") {
            row.querySelector(
                "[data-reference-search]"
            ).focus();
        } else if (value(row, "Kind") === "external") {
            field(row, "Url").focus();
        }
    }

    function chooseRecipe(state, row, id) {
        const recipe = state.options.get(id);

        if (!recipe)
            return;

        const duplicate = rows(state).some(other =>
            other !== row &&
            value(other, "Kind") === "recipe" &&
            value(other, "RecipeId") === id
        );

        if (duplicate) {
            searchStatus(
                row,
                "Opskriften er allerede valgt."
            );
            return;
        }

        cancelSearch(state, row);

        field(row, "RecipeId").value = id;

        row.querySelector(
            "[data-reference-search]"
        ).value = "";

        clearResults(row);
        clearValidation(row);
        searchStatus(row, "");

        renderSelected(state, row);

        // The extra row appears only after completion.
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

            if (!value(row, "RecipeId") ||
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
                    button.dataset.referenceChoose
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
