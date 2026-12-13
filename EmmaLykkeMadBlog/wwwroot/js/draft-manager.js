(() => {
    "use strict";

    // Loaded globally, but only active when the authorized
    // administration dialog is present in the document.
    if (window.EmmaDraftManagerLoaded) {
        return;
    }

    window.EmmaDraftManagerLoaded = true;

    const states = new WeakMap();
    const deleteItems = new WeakMap();

    const endpoint = "/admin/blog-data/drafts";
    const pageSize = 20;
    const validKinds = new Set(["all", "recipe", "blog"]);

    const dateFormatter = new Intl.DateTimeFormat("da-DK", {
        dateStyle: "medium",
        timeStyle: "short",
        timeZone: "Europe/Copenhagen"
    });

    function getDialog() {
        return document.getElementById("draft-manager-dialog");
    }

    function getState(dialog) {
        let state = states.get(dialog);

        if (!state) {
            state = {
                kind: "all",
                page: 1,
                totalPages: 0,
                search: "",
                timer: null,
                controller: null,
                generation: 0,
                opener: null,
                pendingDelete: null,
                deleting: false,
                deleteOpener: null,
                notice: ""
            };

            states.set(dialog, state);
        }

        return state;
    }

    function query(dialog, selector) {
        return dialog.querySelector(selector);
    }

    function cancelRequest(state) {
        state.generation++;

        if (state.timer !== null) {
            clearTimeout(state.timer);
            state.timer = null;
        }

        if (state.controller) {
            state.controller.abort();
            state.controller = null;
        }
    }

    function setBusy(dialog, busy) {
        query(dialog, "[data-dm-content]")
            .setAttribute("aria-busy", String(busy));
    }

    function setMessage(dialog, text, retry = false) {
        query(dialog, "[data-dm-message]").textContent = text;
        query(dialog, "[data-dm-retry]").hidden = !retry;
    }

    function setCount(dialog, kind, value) {
        const node = query(
            dialog,
            `[data-dm-count="${kind}"]`
        );

        if (node) {
            node.textContent = Number.isSafeInteger(value) &&
                value >= 0
                ? `(${value})`
                : "";
        }
    }

    function syncFilters(dialog, state) {
        for (const button of
            dialog.querySelectorAll("[data-dm-kind]")) {
            button.setAttribute(
                "aria-pressed",
                String(button.dataset.dmKind === state.kind)
            );
        }
    }

    function createSvg(kind) {
        const namespace = "http://www.w3.org/2000/svg";

        const svg = document.createElementNS(
            namespace,
            "svg"
        );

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
            recipe: [
                "M4 3v6a3 3 0 0 0 6 0V3",
                "M7 3v18",
                "M20 3c-3 2-4 5-4 9h4",
                "M20 3v18"
            ],
            blog: [
                "M6 3h8l4 4v14H6z",
                "M14 3v5h4",
                "M9 12h6",
                "M9 16h6"
            ],
            edit: [
                "M13 6l5 5",
                "M4 20l5-1 12-12-5-5L4 14z"
            ],
            delete: [
                "M4 7h16",
                "M9 7V4h6v3",
                "M6 7l1 14h10l1-14",
                "M10 11v6",
                "M14 11v6"
            ]
        };

        for (const data of paths[kind] || paths.blog) {
            const path = document.createElementNS(
                namespace,
                "path"
            );

            path.setAttribute("d", data);
            svg.appendChild(path);
        }

        return svg;
    }

    function textElement(tag, className, value) {
        const element = document.createElement(tag);

        element.className = className;
        element.textContent = value;

        return element;
    }

    function formatDate(value) {
        const date = new Date(value);

        if (!Number.isFinite(date.getTime())) {
            return "Ukendt dato";
        }

        return dateFormatter.format(date);
    }

    function recipeEditUrl(item) {
        if (typeof item.slug !== "string" ||
            !/^[a-z0-9-]{1,200}$/i.test(item.slug)) {
            return null;
        }

        return "/admin/opskrift/" +
            encodeURIComponent(item.slug) +
            "/rediger";
    }

    function createRow(item) {
        if (!item ||
            !Number.isSafeInteger(item.id) ||
            item.id <= 0 ||
            !["recipe", "blog"].includes(item.kind)) {
            return null;
        }

        const title = typeof item.title === "string" &&
            item.title.trim()
            ? item.title
            : "Uden titel";

        const row = document.createElement("article");
        row.className = "dm-row";
        row.setAttribute("role", "listitem");

        const icon = document.createElement("span");
        icon.className = "dm-item-icon";
        icon.appendChild(createSvg(item.kind));

        const details = document.createElement("div");
        details.className = "dm-item-details";

        details.appendChild(
            textElement("h3", "dm-item-title", title)
        );

        details.appendChild(
            textElement(
                "p",
                "dm-item-meta",
                item.kind === "recipe"
                    ? "Opskrift"
                    : "Blogindl\u00e6g"
            )
        );

        details.appendChild(
            textElement(
                "p",
                "dm-item-meta",
                "Senest gemt: " +
                    formatDate(item.updatedAt)
            )
        );

        row.append(icon, details);

        const actions = document.createElement("div");
        actions.className = "dm-row-actions";

        if (item.kind === "recipe") {
            const url = recipeEditUrl(item);

            if (url) {
                const link = document.createElement("a");
                link.className = "dm-edit";
                link.href = url;

                link.setAttribute(
                    "aria-label",
                    "Rediger " + title
                );

                link.appendChild(createSvg("edit"));

                link.appendChild(
                    textElement(
                        "span",
                        "dm-edit-label",
                        "Rediger"
                    )
                );

                actions.appendChild(link);
            }
        } else {
            const link = document.createElement("a");

            link.className = "dm-edit";
            link.href =
                "/admin/blog/" +
                String(item.id) +
                "/rediger";

            link.setAttribute(
                "aria-label",
                "Rediger " + title
            );

            link.appendChild(createSvg("edit"));

            link.appendChild(
                textElement(
                    "span",
                    "dm-edit-label",
                    "Rediger"
                )
            );

            actions.appendChild(link);
        }

        if (typeof item.slug === "string" &&
            item.slug.length > 0 &&
            item.slug.length <= 200 &&
            typeof item.updatedAt === "string" &&
            item.updatedAt.length <= 64 &&
            Number.isFinite(
                new Date(item.updatedAt).getTime())) {

            const deleteButton =
                document.createElement("button");

            deleteButton.type = "button";
            deleteButton.className = "dm-delete";
            deleteButton.dataset.dmDelete = "";

            deleteButton.setAttribute(
                "aria-label",
                "Slet kladde: " + title
            );

            deleteButton.title = "Slet kladde";

            deleteButton.appendChild(
                createSvg("delete")
            );

            deleteItems.set(deleteButton, {
                id: item.id,
                kind: item.kind,
                slug: item.slug,
                expectedUpdatedAt: item.updatedAt,
                title
            });

            actions.appendChild(deleteButton);
        }

        row.appendChild(actions);

        return row;
    }

    function render(dialog, state, data) {
        if (!data ||
            !Array.isArray(data.items) ||
            !Number.isSafeInteger(data.totalCount) ||
            !Number.isSafeInteger(data.filteredCount) ||
            !Number.isSafeInteger(data.page) ||
            !Number.isSafeInteger(data.totalPages) ||
            data.totalCount < 0 ||
            data.filteredCount < 0 ||
            data.totalPages < 0 ||
            data.page < 1 ||
            data.items.length > pageSize) {
            throw new Error("Invalid draft response");
        }

        state.page = data.page;
        state.totalPages = data.totalPages;

        setCount(dialog, "all", data.totalCount);
        setCount(dialog, "recipe", data.recipeCount);
        setCount(dialog, "blog", data.blogCount);

        const list = query(dialog, "[data-dm-list]");
        const fragment = document.createDocumentFragment();

        for (const item of data.items) {
            const row = createRow(item);

            if (row) {
                fragment.appendChild(row);
            }
        }

        list.replaceChildren(fragment);

        if (data.items.length === 0) {
            setMessage(
                dialog,
                data.totalCount === 0
                    ? "Du har ingen gemte kladder."
                    : "Ingen kladder matcher din s\u00f8gning."
            );
        } else {
            setMessage(dialog, "");
        }

        const summary =
            data.filteredCount === 1
                ? "1 kladde fundet"
                : `${data.filteredCount} kladder fundet`;

        query(dialog, "[data-dm-summary]").textContent =
            state.notice
                ? state.notice + " " + summary
                : summary;

        state.notice = "";

        query(dialog, "[data-dm-pagination]").hidden =
            data.totalPages <= 1;

        query(dialog, "[data-dm-page]").textContent =
            `Side ${data.page} af ${Math.max(1, data.totalPages)}`;

        query(dialog, "[data-dm-previous]").disabled =
            data.page <= 1;

        query(dialog, "[data-dm-next]").disabled =
            data.page >= data.totalPages;
    }

    async function load(dialog) {
        if (!dialog.open) {
            return;
        }

        const state = getState(dialog);

        cancelRequest(state);

        const generation = state.generation;
        const controller = new AbortController();

        state.controller = controller;

        setBusy(dialog, true);
        setMessage(dialog, "Henter kladder...");

        query(dialog, "[data-dm-list]").replaceChildren();
        query(dialog, "[data-dm-summary]").textContent = "";
        query(dialog, "[data-dm-pagination]").hidden = true;

        const parameters = new URLSearchParams({
            kind: state.kind,
            page: String(state.page),
            pageSize: String(pageSize)
        });

        if (state.search.trim()) {
            parameters.set("search", state.search.trim());
        }

        const timeout = setTimeout(
            () => controller.abort(),
            15000
        );

        try {
            const response = await fetch(
                endpoint + "?" + parameters.toString(),
                {
                    method: "GET",
                    credentials: "same-origin",
                    cache: "no-store",
                    redirect: "error",
                    headers: {
                        Accept: "application/json"
                    },
                    signal: controller.signal
                }
            );

            if (generation !== state.generation ||
                !dialog.open) {
                return;
            }

            if (response.status === 401 ||
                response.status === 403) {
                setMessage(
                    dialog,
                    "Din session er udl\u00f8bet, eller du har ikke adgang. Log ind igen."
                );

                return;
            }

            if (response.status === 429) {
                setMessage(
                    dialog,
                    "For mange foresp\u00f8rgsler. Pr\u00f8v igen om lidt.",
                    true
                );

                return;
            }

            if (!response.ok) {
                throw new Error("Draft request failed");
            }

            const type =
                response.headers.get("content-type") || "";

            if (!type.includes("application/json")) {
                throw new Error("Unexpected response type");
            }

            const data = await response.json();

            if (generation !== state.generation ||
                !dialog.open) {
                return;
            }

            render(dialog, state, data);
        } catch {
            if (generation !== state.generation ||
                !dialog.open) {
                return;
            }

            setMessage(
                dialog,
                "Kladderne kunne ikke hentes. Pr\u00f8v igen.",
                true
            );
        } finally {
            clearTimeout(timeout);

            if (generation === state.generation) {
                state.controller = null;
                setBusy(dialog, false);
            }
        }
    }

    function setDeleting(dialog, state, deleting) {
        state.deleting = deleting;

        query(dialog, "[data-dm-confirm-delete]")
            .disabled = deleting;

        query(dialog, "[data-dm-cancel-delete]")
            .disabled = deleting;

        for (const button of
            dialog.querySelectorAll("[data-dm-close]")) {
            button.disabled = deleting;
        }

        query(dialog, "[data-dm-confirmation]")
            .setAttribute("aria-busy", String(deleting));

        query(dialog, "[data-dm-confirm-delete]")
            .textContent = deleting
                ? "Sletter..."
                : "Slet kladde";
    }

    function showDeleteError(dialog, message) {
        const node = query(
            dialog,
            "[data-dm-confirm-error]"
        );

        node.textContent = message;
        node.hidden = !message;
    }

    function openDeleteConfirmation(dialog, button) {
        const state = getState(dialog);

        if (state.deleting ||
            state.pendingDelete) {
            return;
        }

        const item = deleteItems.get(button);

        if (!item) {
            return;
        }

        cancelRequest(state);
        setBusy(dialog, false);

        state.pendingDelete = item;
        state.deleteOpener = button;

        query(dialog, "[data-dm-confirm-name]")
            .textContent = item.title;

        query(dialog, "[data-dm-confirm-kind]")
            .textContent = item.kind === "recipe"
                ? "Opskrift"
                : "Blogindl\u00e6g";

        showDeleteError(dialog, "");

        dialog.dataset.confirming = "true";

        query(dialog, "[data-dm-confirmation]")
            .hidden = false;

        query(dialog, "[data-dm-cancel-delete]")
            .focus();
    }

    function closeDeleteConfirmation(
        dialog,
        restoreFocus = true
    ) {
        const state = getState(dialog);

        if (state.deleting) {
            return;
        }

        query(dialog, "[data-dm-confirmation]")
            .hidden = true;

        delete dialog.dataset.confirming;

        showDeleteError(dialog, "");

        const opener = state.deleteOpener;

        state.pendingDelete = null;
        state.deleteOpener = null;

        if (restoreFocus && opener &&
            opener.isConnected) {
            opener.focus();
        }
    }

    function getAntiforgery(dialog) {
        const container = query(
            dialog,
            "[data-dm-antiforgery]"
        );

        if (!container) {
            return null;
        }

        const header = container.dataset.dmHeader;
        const field = container.dataset.dmField;

        const input = Array.from(
            container.querySelectorAll(
                'input[type="hidden"]'
            )
        ).find(node => node.name === field);

        if (!header || !input || !input.value) {
            return null;
        }

        return {
            header,
            token: input.value
        };
    }

    function deletionErrorMessage(code, status) {
        switch (code) {
            case "already_published":
                return "Indholdet er blevet udgivet og kan ikke slettes som kladde.";

            case "draft_changed":
            case "conflict":
                return "Kladden er blevet \u00e6ndret. Listen opdateres.";

            case "not_found":
            case "no_draft":
                return "Kladden findes ikke l\u00e6ngere.";

            case "invalid_antiforgery":
                return "Siden er udl\u00f8bet. Genindl\u00e6s siden og pr\u00f8v igen.";

            default:
                if (status === 401 || status === 403) {
                    return "Din session er udl\u00f8bet, eller du har ikke adgang.";
                }

                if (status === 429) {
                    return "For mange foresp\u00f8rgsler. Pr\u00f8v igen om lidt.";
                }

                return "Kladden kunne ikke slettes. Pr\u00f8v igen.";
        }
    }

    async function confirmDelete(dialog) {
        const state = getState(dialog);

        if (state.deleting ||
            !state.pendingDelete ||
            !dialog.open) {
            return;
        }

        const antiforgery = getAntiforgery(dialog);

        if (!antiforgery) {
            showDeleteError(
                dialog,
                "Siden skal genindl\u00e6ses, f\u00f8r du kan slette kladden."
            );

            return;
        }

        const item = state.pendingDelete;

        setDeleting(dialog, state, true);
        showDeleteError(dialog, "");

        let refresh = false;
        let message = "";

        const controller = new AbortController();

        const timeout = setTimeout(
            () => controller.abort(),
            30000
        );

        try {
            const headers = new Headers({
                "Accept": "application/json",
                "Content-Type": "application/json"
            });

            headers.set(
                antiforgery.header,
                antiforgery.token
            );

            const response = await fetch(
                endpoint + "/delete",
                {
                    method: "POST",
                    credentials: "same-origin",
                    cache: "no-store",
                    redirect: "error",
                    headers,
                    signal: controller.signal,

                    body: JSON.stringify({
                        id: item.id,
                        kind: item.kind,
                        slug: item.slug,

                        // Preserve the timestamp exactly.
                        expectedUpdatedAt:
                            item.expectedUpdatedAt
                    })
                }
            );

            if (response.status === 204) {
                refresh = true;
                message = "Kladden er slettet.";
            } else {
                let code = "";

                const contentType =
                    response.headers.get(
                        "content-type"
                    ) || "";

                if (contentType.includes("json")) {
                    try {
                        const result =
                            await response.json();

                        if (typeof result.code === "string") {
                            code = result.code;
                        }
                    } catch {
                        // Never display raw server responses.
                    }
                }

                message = deletionErrorMessage(
                    code,
                    response.status
                );

                refresh =
                    response.status === 404 ||
                    response.status === 409;
            }
        } catch {
            // A network failure does not establish
            // whether the database operation committed.
            refresh = true;

            message =
                "Sletningen kunne ikke bekr\u00e6ftes. Listen opdateres.";
        } finally {
            clearTimeout(timeout);

            setDeleting(dialog, state, false);
        }

        if (!dialog.open) {
            return;
        }

        if (refresh) {
            closeDeleteConfirmation(
                dialog,
                false
            );

            state.notice = message;

            query(dialog, ".dm-close").focus();

            await load(dialog);
        } else {
            showDeleteError(dialog, message);

            query(
                dialog,
                "[data-dm-confirm-delete]"
            ).focus();
        }
    }

    function openDialog(dialog, opener) {
        if (dialog.open) {
            return;
        }

        const state = getState(dialog);

        cancelRequest(state);

        state.opener = opener;
        state.notice = "";
        state.pendingDelete = null;
        state.deleteOpener = null;

        closeDeleteConfirmation(
            dialog,
            false
        );

        state.kind = "all";
        state.page = 1;
        state.search = "";
        state.totalPages = 0;

        query(dialog, "[data-dm-search]").value = "";

        setCount(dialog, "all", null);
        setCount(dialog, "recipe", null);
        setCount(dialog, "blog", null);

        syncFilters(dialog, state);

        const menu = opener.closest("details");

        if (menu) {
            menu.open = false;
        }

        dialog.showModal();

        query(dialog, ".dm-close").focus();

        load(dialog);
    }

    function closeDialog(dialog) {
        if (dialog.open) {
            dialog.close();
        }
    }

    // Delegated events also support Blazor enhanced
    // navigation without duplicate event registration.
    document.addEventListener("click", event => {
        if (!(event.target instanceof Element)) {
            return;
        }

        const opener = event.target.closest(
            "[data-draft-manager-open]"
        );

        if (opener) {
            const dialog = getDialog();

            if (dialog) {
                event.preventDefault();
                openDialog(dialog, opener);
            }

            return;
        }

        const dialog = event.target.closest(
            "#draft-manager-dialog"
        );

        if (!dialog || !dialog.open) {
            return;
        }

        const state = getState(dialog);

        if (state.deleting) {
            event.preventDefault();
            return;
        }

        // Close the persistent native modal before navigating to an editor.
        const editLink = event.target.closest("a.dm-edit[href]");

        if (editLink) {
            closeDialog(dialog);
            return;
        }

        const deleteButton = event.target.closest(
            "[data-dm-delete]"
        );

        if (deleteButton) {
            openDeleteConfirmation(
                dialog,
                deleteButton
            );

            return;
        }

        if (event.target.closest(
            "[data-dm-cancel-delete]"
        )) {
            closeDeleteConfirmation(dialog);
            return;
        }

        if (event.target.closest(
            "[data-dm-confirm-delete]"
        )) {
            confirmDelete(dialog);
            return;
        }

        if (event.target.closest("[data-dm-close]")) {
            if (state.pendingDelete) {
                closeDeleteConfirmation(dialog);
            } else {
                closeDialog(dialog);
            }

            return;
        }

        if (state.pendingDelete) {
            return;
        }

        const filter = event.target.closest("[data-dm-kind]");

        if (filter) {
            const kind = filter.dataset.dmKind;

            if (validKinds.has(kind) &&
                state.kind !== kind) {
                state.kind = kind;
                state.page = 1;

                syncFilters(dialog, state);
                load(dialog);
            }

            return;
        }

        if (event.target.closest("[data-dm-retry]")) {
            load(dialog);
            return;
        }

        if (event.target.closest("[data-dm-previous]") &&
            state.page > 1) {
            state.page--;
            load(dialog);
            return;
        }

        if (event.target.closest("[data-dm-next]") &&
            state.page < state.totalPages) {
            state.page++;
            load(dialog);
        }
    });

    document.addEventListener("input", event => {
        if (!(event.target instanceof HTMLInputElement) ||
            !event.target.matches("[data-dm-search]")) {
            return;
        }

        const dialog = event.target.closest(
            "#draft-manager-dialog"
        );

        if (!dialog || !dialog.open) {
            return;
        }

        const state = getState(dialog);

        state.search = event.target.value.slice(0, 200);
        state.page = 1;

        cancelRequest(state);

        setBusy(dialog, true);
        setMessage(dialog, "S\u00f8ger...");

        query(dialog, "[data-dm-list]").replaceChildren();
        query(dialog, "[data-dm-summary]").textContent = "";
        query(dialog, "[data-dm-pagination]").hidden = true;

        state.timer = setTimeout(() => {
            state.timer = null;
            load(dialog);
        }, 350);
    });

    document.addEventListener("cancel", event => {
        const dialog = event.target;

        if (!(dialog instanceof HTMLDialogElement) ||
            dialog.id !== "draft-manager-dialog") {
            return;
        }

        const state = getState(dialog);

        if (state.deleting) {
            event.preventDefault();
            return;
        }

        if (state.pendingDelete) {
            event.preventDefault();
            closeDeleteConfirmation(dialog);
        }
    }, true);

    document.addEventListener("close", event => {
        const dialog = event.target;

        if (!(dialog instanceof HTMLDialogElement) ||
            dialog.id !== "draft-manager-dialog") {
            return;
        }

        const state = getState(dialog);

        cancelRequest(state);
        setBusy(dialog, false);

        if (!state.deleting) {
            closeDeleteConfirmation(
                dialog,
                false
            );
        }

        query(dialog, "[data-dm-list]").replaceChildren();

        // The original menu item may now be inside a
        // closed dropdown. Restore focus to its summary.
        const opener = state.opener;
        state.opener = null;

        if (opener && opener.isConnected) {
            const menu = opener.closest("details");

            if (menu && !menu.open) {
                const summary = menu.querySelector("summary");

                if (summary) {
                    summary.focus();
                    return;
                }
            }

            opener.focus();
        }
    }, true);
})();
