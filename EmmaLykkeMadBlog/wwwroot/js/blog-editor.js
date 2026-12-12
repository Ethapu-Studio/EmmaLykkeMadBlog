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
                baseline: null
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

            seoTitle: find(
                container,
                "[data-be-seo-title]"
            ).value.trim() || null,

            seoDescription: find(
                container,
                "[data-be-seo-description]"
            ).value.trim() || null
        };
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

        const button = find(
            container,
            "[data-be-save]"
        );

        button.textContent = value
            ? "Gemmer..."
            : container.dataset.bePublished === "true"
                ? "Gem \u00e6ndringer som kladde"
                : "Gem kladde";

        if (state.creationUncertain)
            button.disabled = true;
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

                const failure = new Error(message);

                failure.httpStatus =
                    response.status;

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

    async function save(container) {
        const state = stateFor(container);

        if (state.busy ||
            state.creationUncertain)
            return;

        error(container);

        let fields;

        try {
            fields = readFields(container);
        } catch (failure) {
            error(container, failure.message);
            return;
        }

        if (!getAntiforgery(container)) {
            error(
                container,
                "Sessionen er udl\u00f8bet. Genindl\u00e6s siden."
            );

            return;
        }

        setBusy(container, state, true);
        status(container, "Gemmer kladde...");

        try {
            if (state.id === 0) {
                let created;

                try {
                    created = validateSaveResponse(
                        await request(
                            container,
                            root,
                            "POST",
                            {
                                title: fields.title
                            }
                        )
                    );
                } catch (failure) {
                    // Unknown creation outcome: do not
                    // automatically retry a POST that may
                    // already have committed.
                    if (!failure.httpStatus ||
                        failure.httpStatus >= 500) {

                        state.creationUncertain = true;

                        throw new Error(
                            "Oprettelsen kunne ikke bekr\u00e6ftes. Kontroll\u00e9r Administrer kladder, f\u00f8r du opretter igen."
                        );
                    }

                    throw failure;
                }

                state.id = created.id;

                container.dataset.beId =
                    String(created.id);

                find(
                    container,
                    "[data-be-version]"
                ).value = created.version;

                // Retain the identity immediately if
                // the following draft save fails.
                window.history.replaceState(
                    window.history.state,
                    "",
                    "/admin/blog/" +
                        String(created.id) +
                        "/rediger"
                );

                state.baseline = {
                    version: created.version,
                    title: fields.title,
                    shortDescription: "",
                    categoryId: null,
                    seoTitle: null,
                    seoDescription: null,
                    coverImage: null,
                    blocks: []
                };
            } else if (!state.baseline) {
                state.baseline =
                    await loadBaseline(
                        container,
                        state
                    );
            }

            // Preserve all existing structured blocks
            // and image references while editing metadata.
            const payload = {
                ...state.baseline,
                ...fields,
                version: find(
                    container,
                    "[data-be-version]"
                ).value
            };

            const saved = validateSaveResponse(
                await request(
                    container,
                    root + "/" +
                        String(state.id) +
                        "/draft",
                    "PUT",
                    payload
                )
            );

            if (saved.id !== state.id) {
                throw new Error(
                    "Det gemte blogindl\u00e6g kunne ikke bekr\u00e6ftes."
                );
            }

            state.baseline = {
                ...payload,
                version: saved.version
            };

            find(
                container,
                "[data-be-version]"
            ).value = saved.version;

            state.dirty = false;

            find(
                container,
                "[data-be-status]"
            ).textContent =
                container.dataset.bePublished === "true"
                    ? "Udgivet \u00b7 Kladde gemt"
                    : "Kladde";

            status(
                container,
                "Kladden er gemt."
            );
        } catch (failure) {
            state.dirty = true;

            status(container, "");

            error(
                container,
                failure instanceof TypeError ||
                failure.name === "AbortError"
                    ? "Gemningen kunne ikke bekr\u00e6ftes. Dine indtastninger er bevaret. Kontroll\u00e9r kladden, f\u00f8r du pr\u00f8ver igen."
                    : failure.message ||
                      "Kladden kunne ikke gemmes."
            );
        } finally {
            setBusy(container, state, false);
        }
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
})();
