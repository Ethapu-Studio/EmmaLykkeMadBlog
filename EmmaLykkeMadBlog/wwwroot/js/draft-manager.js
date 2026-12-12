(() => {
    "use strict";

    // Loaded globally, but only active when the authorized
    // administration dialog is present in the document.
    if (window.EmmaDraftManagerLoaded) {
        return;
    }

    window.EmmaDraftManagerLoaded = true;

    const states = new WeakMap();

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
                opener: null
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

                row.appendChild(link);
            }
        } else {
            // Enabled when the actual blog editor route
            // is implemented. No broken links meanwhile.
            const button = document.createElement("button");

            button.type = "button";
            button.className = "dm-edit";
            button.disabled = true;

            button.title =
                "Blogeditoren er endnu ikke klar.";

            button.setAttribute(
                "aria-label",
                "Redigering af blogindl\u00e6g kommer snart"
            );

            button.appendChild(createSvg("edit"));
            row.appendChild(button);
        }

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

        query(dialog, "[data-dm-summary]").textContent =
            data.filteredCount === 1
                ? "1 kladde fundet"
                : `${data.filteredCount} kladder fundet`;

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

    function openDialog(dialog, opener) {
        if (dialog.open) {
            return;
        }

        const state = getState(dialog);

        cancelRequest(state);

        state.opener = opener;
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

        if (event.target.closest("[data-dm-close]")) {
            closeDialog(dialog);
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

    document.addEventListener("close", event => {
        const dialog = event.target;

        if (!(dialog instanceof HTMLDialogElement) ||
            dialog.id !== "draft-manager-dialog") {
            return;
        }

        const state = getState(dialog);

        cancelRequest(state);
        setBusy(dialog, false);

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
