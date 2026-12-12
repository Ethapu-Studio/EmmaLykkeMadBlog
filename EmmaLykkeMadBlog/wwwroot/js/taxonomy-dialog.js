(() => {
    "use strict";

    const initialized = new WeakMap();

    function initialize(dialog) {
        if (initialized.has(dialog))
            return initialized.get(dialog);

        const find = selector => dialog.querySelector(selector);

        const tokenForm = find("[data-taxonomy-token]");
        const createForm = find("[data-taxonomy-create]");
        const nameInput = find("[data-taxonomy-name]");
        const nameLabel = find("[data-taxonomy-name-label]");
        const description = find("[data-taxonomy-description]");
        const itemsElement = find("[data-taxonomy-items]");
        const statusElement = find("[data-taxonomy-status]");
        const errorElement = find("[data-taxonomy-error]");

        const orderActions = find("[data-taxonomy-order-actions]");
        const saveOrder = find("[data-taxonomy-save-order]");
        const resetOrder = find("[data-taxonomy-reset-order]");

        const confirmPanel = find("[data-taxonomy-confirm]");
        const confirmText = find("[data-taxonomy-confirm-text]");
        const confirmDelete = find("[data-taxonomy-confirm-delete]");
        const cancelDelete = find("[data-taxonomy-cancel-delete]");

        const refreshButton = find("[data-taxonomy-refresh]");
        const viewButtons = [...dialog.querySelectorAll(
            "[data-taxonomy-view]"
        )];

        let categories = [];
        let tags = [];
        let automaticCategory = null;
        let originalOrder = [];

        let draggedCategoryId = null;
        let dragTargetId = null;
        let dragAfterTarget = false;

        let view = "categories";
        let busy = false;
        let loaded = false;
        let requiresRefresh = false;
        let changed = false;
        let editing = null;
        let pendingDelete = null;
        let trigger = null;

        const currentItems = () =>
            view !== "tags" ? categories : tags;

        const singular = () =>
            view !== "tags" ? "kategori" : "tag";

        const currentOrder = () =>
            categories.map(item => item.id);

        function orderChanged() {
            const ids = currentOrder();

            return ids.length !== originalOrder.length ||
                ids.some((id, index) => id !== originalOrder[index]);
        }

        function showError(message = "") {
            errorElement.textContent = message;
            errorElement.hidden = !message;
        }

        function showStatus(message = "") {
            statusElement.textContent = message;
        }

        function makeButton(text, handler, label = text) {
            const button = document.createElement("button");

            button.type = "button";
            button.className = "taxonomy-row-button";
            button.textContent = text;
            button.setAttribute("aria-label", label);
            button.addEventListener("click", handler);

            return button;
        }

        function setBusy(value) {
            busy = value;
            dialog.setAttribute("aria-busy", String(value));
            render();
        }

        function render() {
            clearDragState();

            const categoryView = view !== "tags";
            const unsaved = orderChanged();

            viewButtons.forEach(button => {
                button.setAttribute(
                    "aria-pressed",
                    String(button.dataset.taxonomyView === view)
                );

                button.disabled = busy || !!pendingDelete;
            });

            nameLabel.textContent =
                view === "blog"
                    ? "Ny blogkategori"
                    : categoryView
                        ? "Ny kategori"
                        : "Nyt tag";

            description.textContent = view === "blog"
                ? "Træk blogkategorierne i den ønskede rækkefølge, eller brug pilene."
                : categoryView
                    ? "Træk kategorierne i den ønskede rækkefølge, eller brug pilene. Emmas Favoritter ligger altid først."
                    : "Tags kan bruges til at beskrive og finde opskrifter.";

            itemsElement.setAttribute(
                "aria-label",
                view === "blog"
                    ? "Blogkategorier"
                    : categoryView
                        ? "Opskriftskategorier"
                        : "Tags"
            );

            nameInput.disabled = busy ||
                !loaded ||
                requiresRefresh ||
                unsaved ||
                !!editing ||
                !!pendingDelete;

            find("[data-taxonomy-add]").disabled =
                nameInput.disabled;

            refreshButton.disabled =
                busy || !!pendingDelete;

            orderActions.hidden = !categoryView || !unsaved;

            saveOrder.disabled =
                busy || requiresRefresh || !loaded;

            resetOrder.disabled = busy;

            confirmPanel.hidden = !pendingDelete;
            confirmDelete.disabled = busy || requiresRefresh;
            cancelDelete.disabled = busy;

            itemsElement.replaceChildren();

            if (!loaded) return;

            const items = currentItems();

            if (view === "categories" && automaticCategory) {
                itemsElement.append(
                    renderAutomaticCategory(automaticCategory)
                );
            }

            if (items.length === 0) {
                const empty = document.createElement("p");

                empty.className = "auth-hint";
                empty.textContent = view === "blog"
                    ? "Der er endnu ingen blogkategorier."
                    : categoryView
                        ? "Der er endnu ingen øvrige kategorier."
                        : "Der er endnu ingen tags.";

                itemsElement.append(empty);
                return;
            }

            items.forEach((item, index) => {
                itemsElement.append(
                    renderItem(item, index, items.length)
                );
            });
        }

        function renderAutomaticCategory(item) {
            const row = document.createElement("div");

            row.className =
                "taxonomy-row taxonomy-automatic";

            row.dataset.taxonomyAutomatic = "true";

            const info = document.createElement("div");
            info.className = "taxonomy-item-info";

            const name = document.createElement("span");
            name.className = "taxonomy-item-name";
            name.textContent = item.name;

            const count = document.createElement("span");
            count.className = "taxonomy-item-count";

            const total = item.recipeCount;
            const published = item.publishedRecipeCount;

            count.textContent =
                `${total} ${total === 1 ? "opskrift" : "opskrifter"}` +
                ` · ${published} udgivet`;

            const explanation = document.createElement("span");
            explanation.className = "taxonomy-item-count";
            explanation.textContent =
                "Automatisk kategori · Fast placering";

            info.append(name, count, explanation);

            const actions = document.createElement("div");
            actions.className = "taxonomy-item-actions";

            const locked = document.createElement("span");
            locked.className = "taxonomy-locked";
            locked.textContent = "Låst";
            locked.title =
                "Kategorien kan ikke flyttes, redigeres eller slettes.";

            actions.append(locked);

            row.append(info, actions);

            return row;
        }

        function renderItem(item, index, count) {
            const row = document.createElement("div");

            row.className = "taxonomy-row";
            row.dataset.taxonomyId = String(item.id);

            const info = document.createElement("div");
            info.className = "taxonomy-item-info";

            const name = document.createElement("span");
            name.className = "taxonomy-item-name";
            name.textContent = item.name;

            const countText = document.createElement("span");
            countText.className = "taxonomy-item-count";

            const total = item.recipeCount;
            const published = item.publishedRecipeCount;

            const contentName = view === "blog"
                ? "blogindlæg"
                : total === 1
                    ? "opskrift"
                    : "opskrifter";

            countText.textContent =
                `${total} ${contentName}` +
                ` · ${published} udgivet`;

            info.append(name, countText);

            const actions = document.createElement("div");
            actions.className = "taxonomy-item-actions";

            const blocked =
                busy ||
                requiresRefresh ||
                !!pendingDelete ||
                !!editing;

            if (view !== "tags") {
                const up = makeButton(
                    "↑",
                    () => moveCategory(index, -1),
                    `Flyt ${item.name} op`
                );

                const down = makeButton(
                    "↓",
                    () => moveCategory(index, 1),
                    `Flyt ${item.name} ned`
                );

                up.dataset.direction = "up";
                down.dataset.direction = "down";

                up.disabled = blocked || index === 0;

                down.disabled =
                    blocked || index === count - 1;

                actions.append(up, down);
            }

            const rename = makeButton(
                "Rediger",
                () => beginRename(item),
                `Rediger ${item.name}`
            );

            rename.disabled = blocked || orderChanged();

            const remove = makeButton(
                "Slet",
                () => beginDelete(item),
                `Slet ${item.name}`
            );

            const categoryInUse =
                view !== "tags" && item.recipeCount > 0;

            remove.disabled =
                blocked || orderChanged() || categoryInUse;

            if (categoryInUse) {
                remove.title = view === "blog"
                    ? "Kategorien bruges af blogindlæg og kan ikke slettes."
                    : "Kategorien bruges af opskrifter og kan ikke slettes.";

                const explanation =
                    document.createElement("span");

                explanation.className = "taxonomy-item-count";
                explanation.textContent = "Kan ikke slettes";

                info.append(explanation);
            }

            actions.append(rename, remove);

            if (view !== "tags") {
                row.classList.add("taxonomy-sortable");

                const handle = document.createElement("span");

                handle.className = "taxonomy-drag-handle";
                handle.textContent = "\u2807\u2807";
                handle.setAttribute("aria-hidden", "true");
                handle.title = `Træk for at flytte ${item.name}`;

                handle.draggable = !blocked;

                if (blocked)
                    handle.classList.add("taxonomy-drag-disabled");

                handle.addEventListener("dragstart", event => {
                    startCategoryDrag(event, item.id, row);
                });

                handle.addEventListener("dragend", clearDragState);

                row.append(handle);
            }

            row.append(info, actions);

            if (editing?.id === item.id &&
                editing?.view === view) {
                row.append(renderRename(item));
            }

            return row;
        }

        function renderRename(item) {
            const form = document.createElement("form");
            form.className = "taxonomy-rename";

            const label = document.createElement("label");
            label.textContent = "Nyt navn";

            const input = document.createElement("input");

            input.type = "text";
            input.required = true;
            input.maxLength = 100;
            input.autocomplete = "off";
            input.value = editing.name;
            input.disabled = busy;
            input.id = `taxonomy-rename-${item.id}`;

            label.htmlFor = input.id;

            input.addEventListener("input", () => {
                if (editing)
                    editing.name = input.value;
            });

            const actions = document.createElement("div");
            actions.className = "taxonomy-rename-actions";

            const cancel = makeButton("Annuller", () => {
                editing = null;
                render();
                focusRowButton(item.id, "Rediger");
            });

            cancel.disabled = busy;

            const save = document.createElement("button");

            save.type = "submit";
            save.className = "taxonomy-row-button";
            save.textContent = "Gem navn";
            save.disabled = busy;

            actions.append(cancel, save);
            form.append(label, input, actions);

            form.addEventListener("submit", async event => {
                event.preventDefault();

                if (busy || !editing) return;

                const value = input.value.trim();

                if (!value) {
                    showError("Indtast et navn.");
                    return;
                }

                const operation =
                    view !== "tags"
                        ? "rename-category"
                        : "rename-tag";

                await mutate(operation, {
                    Id: item.id,
                    Name: value
                }, "Navnet er gemt.", () => {
                    focusRowButton(item.id, "Rediger");
                });
            });

            return form;
        }

        function focusRowButton(id, text) {
            const rows = [...itemsElement.children];

            const row = rows.find(element =>
                element.dataset.taxonomyId === String(id)
            );

            const button = row && [...row.querySelectorAll(
                "button"
            )].find(element =>
                element.textContent === text &&
                !element.disabled
            );

            (button || nameInput).focus({
                preventScroll: true
            });
        }

        function beginRename(item) {
            if (busy || orderChanged() || requiresRefresh)
                return;

            showError();
            showStatus();

            editing = {
                id: item.id,
                view,
                name: item.name
            };

            render();

            itemsElement.querySelector(
                ".taxonomy-rename input"
            )?.focus();
        }

        function beginDelete(item) {
            if (busy || orderChanged() || requiresRefresh)
                return;

            if (view !== "tags" && item.recipeCount > 0)
                return;

            showError();
            showStatus();

            pendingDelete = {
                id: item.id,
                view,
                name: item.name
            };

            if (view === "tags" && item.recipeCount > 0) {
                confirmText.textContent =
                    `Vil du slette tagget "${item.name}"? ` +
                    `Det fjernes fra ${item.recipeCount} ` +
                    `opskrifter. Opskrifterne slettes ikke.`;
            } else {
                confirmText.textContent =
                    `Vil du slette "${item.name}"?`;
            }

            render();

            cancelDelete.focus();

            confirmPanel.scrollIntoView({
                block: "nearest"
            });
        }

        function canDragCategories() {
            return dialog.open &&
                view !== "tags" &&
                loaded &&
                !busy &&
                !requiresRefresh &&
                !editing &&
                !pendingDelete;
        }

        function clearDropIndicators() {
            itemsElement.querySelectorAll(
                ".taxonomy-drop-before, .taxonomy-drop-after"
            ).forEach(row => {
                row.classList.remove(
                    "taxonomy-drop-before",
                    "taxonomy-drop-after"
                );
            });
        }

        function clearDragState() {
            draggedCategoryId = null;
            dragTargetId = null;
            dragAfterTarget = false;

            clearDropIndicators();

            itemsElement.querySelectorAll(
                ".taxonomy-dragging"
            ).forEach(row => {
                row.classList.remove("taxonomy-dragging");
            });

            itemsElement.classList.remove(
                "taxonomy-is-dragging"
            );
        }

        function startCategoryDrag(event, id, row) {
            if (!canDragCategories() ||
                !event.dataTransfer ||
                !categories.some(item => item.id === id)) {
                event.preventDefault();
                return;
            }

            clearDragState();

            draggedCategoryId = id;

            event.dataTransfer.effectAllowed = "move";

            // No names, tokens or private data in the drag payload.
            event.dataTransfer.setData(
                "text/plain",
                String(id)
            );

            if (typeof event.dataTransfer.setDragImage === "function") {
                const bounds = row.getBoundingClientRect();

                event.dataTransfer.setDragImage(
                    row,
                    Math.min(24, bounds.width / 2),
                    Math.min(24, bounds.height / 2)
                );
            }

            row.classList.add("taxonomy-dragging");
            itemsElement.classList.add("taxonomy-is-dragging");
        }

        function getDropPosition(event) {
            if (!(event.target instanceof Element))
                return null;

            const row = event.target.closest(
                ".taxonomy-row[data-taxonomy-id]"
            );

            if (!row || !itemsElement.contains(row))
                return null;

            const id = Number(row.dataset.taxonomyId);

            if (id === draggedCategoryId ||
                !categories.some(item => item.id === id))
                return null;

            const bounds = row.getBoundingClientRect();

            return {
                row,
                id,
                after: event.clientY >
                    bounds.top + bounds.height / 2
            };
        }

        itemsElement.addEventListener("dragover", event => {
            if (draggedCategoryId === null ||
                !canDragCategories())
                return;

            const target = getDropPosition(event);

            clearDropIndicators();

            if (!target) {
                dragTargetId = null;

                if (event.dataTransfer)
                    event.dataTransfer.dropEffect = "none";

                return;
            }

            event.preventDefault();

            dragTargetId = target.id;
            dragAfterTarget = target.after;

            if (event.dataTransfer)
                event.dataTransfer.dropEffect = "move";

            target.row.classList.add(
                target.after
                    ? "taxonomy-drop-after"
                    : "taxonomy-drop-before"
            );
        });

        itemsElement.addEventListener("dragleave", event => {
            if (event.relatedTarget instanceof Node &&
                itemsElement.contains(event.relatedTarget))
                return;

            clearDropIndicators();
            dragTargetId = null;
        });

        itemsElement.addEventListener("drop", event => {
            if (draggedCategoryId === null)
                return;

            event.preventDefault();

            const target = getDropPosition(event);

            if (!canDragCategories() || !target) {
                clearDragState();
                return;
            }

            const sourceId = draggedCategoryId;
            const targetId = target.id;
            const after = target.after;

            const from = categories.findIndex(
                item => item.id === sourceId
            );

            if (from < 0 || sourceId === targetId) {
                clearDragState();
                return;
            }

            const next = [...categories];

            const [item] = next.splice(from, 1);

            const targetIndex = next.findIndex(
                entry => entry.id === targetId
            );

            if (targetIndex < 0) {
                clearDragState();
                return;
            }

            const destination =
                targetIndex + (after ? 1 : 0);

            next.splice(destination, 0, item);

            clearDragState();

            // The automatic category is not part of this array.
            // It cannot become a source or destination.
            if (next.every(
                (entry, index) => entry.id === categories[index].id
            )) {
                return;
            }

            categories = next;

            showError();

            if (orderChanged()) {
                const position =
                    destination + (automaticCategory ? 2 : 1);

                showStatus(
                    `${item.name} er flyttet til plads ${position}. ` +
                    "Husk at gemme rækkefølgen."
                );
            } else {
                showStatus("Den oprindelige rækkefølge er gendannet.");
            }

            render();

            const row = [...itemsElement.children].find(
                element =>
                    element.dataset.taxonomyId === String(sourceId)
            );

            const button = row?.querySelector(
                "[data-direction]:not(:disabled)"
            );

            (button || nameInput).focus({
                preventScroll: true
            });
        });

        function moveCategory(index, direction) {
            if (busy || requiresRefresh ||
                editing || pendingDelete ||
                view === "tags")
                return;

            const target = index + direction;

            if (target < 0 || target >= categories.length)
                return;

            const item = categories[index];

            [categories[index], categories[target]] =
                [categories[target], categories[index]];

            showError();

            showStatus(
                `${item.name} er flyttet til plads ${target + (automaticCategory ? 2 : 1)}. ` +
                "Husk at gemme rækkefølgen."
            );

            render();

            const row = [...itemsElement.children].find(
                element => element.dataset.taxonomyId === String(item.id)
            );

            const preferred = direction < 0 ? "up" : "down";

            const button = row?.querySelector(
                `[data-direction="${preferred}"]:not(:disabled)`
            ) || row?.querySelector("button:not(:disabled)");

            (button || saveOrder).focus({
                preventScroll: true
            });
        }

        function discardOrder() {
            const byId = new Map(
                categories.map(item => [item.id, item])
            );

            categories = originalOrder
                .map(id => byId.get(id))
                .filter(Boolean);

            showError();
            showStatus("Ændringer i rækkefølgen er annulleret.");

            render();
        }

        async function responseError(response) {
            try {
                const body = await response.json();

                if (typeof body.message === "string")
                    return body.message;
            } catch {
                // Use a controlled fallback.
            }

            if (response.status === 401 ||
                response.status === 403)
                return "Du har ikke adgang. Log ind igen.";

            if (response.status === 429)
                return "For mange forespørgsler. Prøv igen om lidt.";

            return "Ændringen kunne ikke bekræftes. Opdatér listen.";
        }

        async function loadBlogCategories() {
            const response = await fetch(
                "/admin/blog-data/categories",
                {
                    method: "GET",
                    credentials: "same-origin",
                    redirect: "error",
                    cache: "no-store",
                    headers: {
                        "Accept": "application/json"
                    }
                }
            );

            if (response.status !== 200)
                throw new Error(
                    await responseError(response)
                );

            const data = await response.json();

            if (!Array.isArray(data)) {
                throw new Error(
                    "Blogkategorierne kunne ikke indlæses."
                );
            }

            const seen = new Set();

            const mapped = data.map(item => {
                if (!item ||
                    !Number.isSafeInteger(item.id) ||
                    item.id <= 0 ||
                    seen.has(item.id) ||
                    typeof item.name !== "string" ||
                    typeof item.slug !== "string" ||
                    !Number.isSafeInteger(item.sortOrder) ||
                    item.sortOrder < 0 ||
                    !Number.isSafeInteger(item.articleCount) ||
                    item.articleCount < 0 ||
                    !Number.isSafeInteger(
                        item.publishedArticleCount
                    ) ||
                    item.publishedArticleCount < 0) {

                    throw new Error(
                        "Blogkategorierne kunne ikke indlæses."
                    );
                }

                seen.add(item.id);

                // Normalize blog counts into the existing
                // reusable taxonomy row representation.
                //
                // This is a local UI mapping only.
                // Recipe and blog data remain independent.
                return {
                    id: item.id,
                    name: item.name,
                    slug: item.slug,
                    sortOrder: item.sortOrder,
                    recipeCount: item.articleCount,
                    publishedRecipeCount:
                        item.publishedArticleCount
                };
            });

            categories = mapped.sort(
                (a, b) =>
                    a.sortOrder - b.sortOrder ||
                    a.id - b.id
            );

            tags = [];
            automaticCategory = null;

            originalOrder = currentOrder();

            loaded = true;
            requiresRefresh = false;
        }

        async function load() {
            if (view === "blog") {
                await loadBlogCategories();
                return;
            }

            const response = await fetch("/admin/taxonomy", {
                method: "GET",
                credentials: "same-origin",
                redirect: "error",
                cache: "no-store",
                headers: {
                    "Accept": "application/json"
                }
            });

            if (response.status !== 200)
                throw new Error(await responseError(response));

            const data = await response.json();

            if (!Array.isArray(data.categories) ||
                !Array.isArray(data.tags))
                throw new Error("Listen kunne ikke indlæses.");

            categories = data.categories;
            tags = data.tags;
            automaticCategory = data.automaticCategory ?? null;
            originalOrder = currentOrder();

            loaded = true;
            requiresRefresh = false;
        }

        async function refresh() {
            if (busy) return;

            if (orderChanged() || editing) {
                if (!window.confirm(
                    "Vil du annullere dine ikke-gemte ændringer?"
                ))
                    return;
            }

            editing = null;
            pendingDelete = null;

            showError();
            showStatus("Indlæser liste...");
            setBusy(true);

            try {
                await load();
                showStatus();
            } catch (error) {
                requiresRefresh = true;
                showStatus();

                showError(error.message ||
                    "Listen kunne ikke indlæses.");
            } finally {
                setBusy(false);
            }
        }

        async function sendBlogMutation(
            operation,
            fields
        ) {
            const root = "/admin/blog-data/categories";

            const header =
                tokenForm.dataset.taxonomyAntiforgeryHeader;

            const field =
                tokenForm.dataset.taxonomyAntiforgeryField;

            const token =
                new FormData(tokenForm).get(field || "");

            if (!header ||
                typeof token !== "string" ||
                !token) {

                throw new Error(
                    "Sessionen er udløbet. Genindlæs siden og prøv igen."
                );
            }

            let url = root;
            let method;
            let body;

            function requireId(value) {
                if (!Number.isSafeInteger(value) ||
                    value <= 0) {
                    throw new Error(
                        "Kategorien er ugyldig."
                    );
                }

                return String(value);
            }

            function readOrder(value) {
                if (typeof value !== "string") {
                    throw new Error(
                        "Rækkefølgen er ugyldig."
                    );
                }

                if (!value)
                    return [];

                const entries = value.split(",");

                if (entries.length > 1000 ||
                    entries.some(
                        entry => !/^[1-9]\d*$/.test(entry)
                    )) {

                    throw new Error(
                        "Rækkefølgen er ugyldig."
                    );
                }

                const ids = entries.map(Number);

                if (ids.some(
                    id =>
                        !Number.isSafeInteger(id) ||
                        id > 2147483647
                ) ||
                    new Set(ids).size !== ids.length) {

                    throw new Error(
                        "Rækkefølgen er ugyldig."
                    );
                }

                return ids;
            }

            // Explicit operation allowlist.
            // Never accept arbitrary URLs or HTTP methods.

            switch (operation) {
                case "create-category":
                    method = "POST";

                    body = {
                        name: fields.Name
                    };

                    break;

                case "rename-category":
                    method = "PUT";

                    url += "/" +
                        requireId(fields.Id);

                    body = {
                        name: fields.Name
                    };

                    break;

                case "delete-category":
                    method = "DELETE";

                    url += "/" +
                        requireId(fields.Id);

                    break;

                case "reorder-categories":
                    method = "PUT";
                    url += "/order";

                    body = {
                        categoryIds: readOrder(
                            fields.CategoryIds
                        ),

                        expectedCategoryIds: readOrder(
                            fields.ExpectedCategoryIds
                        )
                    };

                    break;

                default:
                    throw new Error(
                        "Handlingen er ugyldig."
                    );
            }

            const headers = new Headers({
                "Accept": "application/json"
            });

            headers.set(header, token);

            if (body !== undefined) {
                headers.set(
                    "Content-Type",
                    "application/json"
                );
            }

            return fetch(url, {
                method,
                credentials: "same-origin",
                redirect: "error",
                cache: "no-store",
                headers,
                body: body === undefined
                    ? undefined
                    : JSON.stringify(body)
            });
        }

        async function mutate(
            operation,
            fields,
            successMessage,
            afterSuccess
        ) {
            if (busy || requiresRefresh) return;

            showError();
            showStatus("Gemmer ændringer...");

            const data = new FormData(tokenForm);

            for (const [key, value] of Object.entries(fields))
                data.set(key, String(value));

            setBusy(true);

            let saved = false;

            try {
                const response = view === "blog"
                    ? await sendBlogMutation(
                        operation,
                        fields
                    )
                    : await fetch(
                        `/admin/taxonomy/${operation}`,
                        {
                            method: "POST",
                            credentials: "same-origin",
                            redirect: "error",
                            cache: "no-store",
                            body: data,
                            headers: {
                                "Accept": "application/json"
                            }
                        }
                    );

                if (response.status !== 204) {
                    const message = await responseError(response);

                    if (response.status === 409 ||
                        response.status === 404 ||
                        response.status >= 500) {
                        requiresRefresh = true;
                        changed = true;
                        pendingDelete = null;
                    }

                    throw new Error(message);
                }

                saved = true;
                changed = true;

                editing = null;
                pendingDelete = null;

                if (operation.startsWith("create-"))
                    nameInput.value = "";

                // Reload authoritative server ordering and counts.
                await load();

                showStatus(successMessage);
            } catch (error) {
                if (saved) {
                    requiresRefresh = true;

                    showStatus("Ændringen er gemt.");

                    showError(
                        "Listen kunne ikke opdateres. " +
                        "Tryk på Opdatér liste."
                    );
                } else {
                    // A network failure may occur after a server commit.
                    if (error instanceof TypeError) {
                        requiresRefresh = true;
                        changed = true;
                        pendingDelete = null;
                    }

                    showStatus();

                    showError(error.message ||
                        "Ændringen kunne ikke bekræftes.");
                }
            } finally {
                setBusy(false);

                if (saved && !requiresRefresh)
                    afterSuccess?.();
                else if (requiresRefresh)
                    refreshButton.focus();
            }
        }

        createForm.addEventListener("submit", async event => {
            event.preventDefault();

            if (busy || !loaded || requiresRefresh ||
                orderChanged() || editing || pendingDelete)
                return;

            const name = nameInput.value.trim();

            if (!name) {
                showError("Indtast et navn.");
                nameInput.focus();
                return;
            }

            const operation =
                view !== "tags"
                    ? "create-category"
                    : "create-tag";

            await mutate(
                operation,
                { Name: name },
                view !== "tags"
                    ? "Kategorien er oprettet."
                    : "Tagget er oprettet.",
                () => nameInput.focus()
            );
        });

        viewButtons.forEach(button => {
            button.addEventListener("click", async () => {
                if (busy || pendingDelete) return;

                const next = button.dataset.taxonomyView;

                if (!["categories", "tags", "blog"].includes(next))
                    return;

                if (next === view) return;

                if (editing || orderChanged()) {
                    if (!window.confirm(
                        "Vil du annullere dine ikke-gemte ændringer?"
                    ))
                        return;
                }

                if (orderChanged())
                    discardOrder();

                const sourceChanged =
                    (view === "blog") !==
                    (next === "blog");

                editing = null;
                view = next;

                nameInput.value = "";

                showError();
                showStatus();

                if (sourceChanged) {
                    categories = [];
                    tags = [];
                    automaticCategory = null;
                    originalOrder = [];

                    loaded = false;
                    requiresRefresh = false;

                    render();

                    await refresh();

                    return;
                }

                render();
            });
        });

        saveOrder.addEventListener("click", async () => {
            if (busy || !loaded ||
                requiresRefresh || !orderChanged())
                return;

            await mutate(
                "reorder-categories",
                {
                    CategoryIds: currentOrder().join(","),
                    ExpectedCategoryIds: originalOrder.join(",")
                },
                "Rækkefølgen er gemt.",
                () => nameInput.focus()
            );
        });

        resetOrder.addEventListener("click", () => {
            if (!busy) {
                discardOrder();
                nameInput.focus();
            }
        });

        cancelDelete.addEventListener("click", () => {
            if (busy) return;

            const id = pendingDelete?.id;

            pendingDelete = null;

            render();

            if (id)
                focusRowButton(id, "Slet");
        });

        confirmDelete.addEventListener("click", async () => {
            if (busy || !pendingDelete || requiresRefresh)
                return;

            const target = pendingDelete;

            const operation =
                target.view !== "tags"
                    ? "delete-category"
                    : "delete-tag";

            await mutate(
                operation,
                {
                    Id: target.id,
                    ConfirmRemoveAssociations: "true"
                },
                target.view !== "tags"
                    ? "Kategorien er slettet."
                    : "Tagget er slettet.",
                () => nameInput.focus()
            );
        });

        refreshButton.addEventListener("click", refresh);

        function close() {
            if (busy) return;

            if (orderChanged() || editing) {
                if (!window.confirm(
                    "Vil du lukke uden at gemme dine ændringer?"
                ))
                    return;
            }

            dialog.close();
        }

        find("[data-taxonomy-close]")
            .addEventListener("click", close);

        dialog.addEventListener("cancel", event => {
            event.preventDefault();

            if (pendingDelete && !busy) {
                cancelDelete.click();
                return;
            }

            close();
        });

        dialog.addEventListener("close", () => {
            clearDragState();

            if (changed) {
                // Refresh public category names and ordering.
                window.location.reload();
                return;
            }

            const account = trigger?.closest("details");

            if (account) {
                account.querySelector("summary")?.focus();
            } else {
                trigger?.focus();
            }
        });

        async function open(source) {
            if (dialog.open || busy) return;

            trigger = source;
            changed = false;
            loaded = false;
            requiresRefresh = false;

            categories = [];
            tags = [];
            automaticCategory = null;
            originalOrder = [];

            editing = null;
            pendingDelete = null;
            view = "categories";

            nameInput.value = "";

            showError();
            showStatus();

            render();

            dialog.showModal();

            await refresh();

            if (loaded && !requiresRefresh)
                nameInput.focus();
        }

        const controller = { open };

        initialized.set(dialog, controller);

        return controller;
    }

    // Delegation also supports Blazor enhanced navigation.
    document.addEventListener("click", event => {
        if (!(event.target instanceof Element))
            return;

        const trigger = event.target.closest(
            "[data-taxonomy-open]"
        );

        if (!trigger) return;

        const dialog = document.querySelector(
            "[data-taxonomy-dialog]"
        );

        if (!dialog || dialog.open) return;

        event.preventDefault();

        const account = trigger.closest("details");

        if (account)
            account.open = false;

        initialize(dialog).open(trigger);
    });
})();
