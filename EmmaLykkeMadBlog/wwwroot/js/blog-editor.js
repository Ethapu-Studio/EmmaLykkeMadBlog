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

            // Public metadata is derived from the
            // article title and short description.
            // No administrator-managed SEO fields.
            seoTitle: null,
            seoDescription: null
        };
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
            state.saveUncertain;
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

        if (value) {
            button.textContent = "Gemmer...";
        }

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

    async function save(container) {
        const state = stateFor(container);

        if (state.busy ||
            state.creationUncertain ||
            state.saveUncertain) {
            return;
        }

        error(container);

        let fields;

        try {
            fields = readFields(container);
        } catch (failure) {
            error(container, failure.message);
            return;
        }

        const publishing =
            publicationRequested(container);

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

            // Preserve structured blocks and images.
            // The visual editor will take ownership of
            // these fields during Stage 8.5.
            const draft = {
                ...state.baseline,
                ...fields,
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
})();
