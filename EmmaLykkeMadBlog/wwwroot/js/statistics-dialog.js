(() => {
    "use strict";

    // Loaded globally, but only active when the authorized
    // statistics dialog is present in the document.
    if (window.EmmaStatisticsLoaded) {
        return;
    }

    window.EmmaStatisticsLoaded = true;

    const endpoint = "/admin/statistics-data";
    const validDays = new Set([7, 30, 90]);
    const validTabs = ["overview", "recipes", "blog", "crawlers"];
    const unavailableText = "Statistikken kan ikke hentes lige nu. Prøv igen om lidt.";
    const deniedText = "Du har ikke adgang. Log ind igen.";

    const numberFormat = new Intl.NumberFormat("da-DK");

    const dateFormat = new Intl.DateTimeFormat("da-DK", {
        day: "numeric",
        month: "short",
        timeZone: "UTC"
    });

    const timeFormat = new Intl.DateTimeFormat("da-DK", {
        hour: "2-digit",
        minute: "2-digit"
    });

    const kindNames = {
        SearchEngine: "Søgemaskine",
        AiCrawler: "AI-crawler",
        SeoTool: "SEO-værktøj",
        SocialPreview: "Delingsvisning",
        Other: "Anden bot"
    };

    const state = {
        days: 30,
        tab: "overview",
        controller: null,
        generation: 0,
        opener: null
    };

    function getDialog() {
        return document.querySelector("[data-stats-dialog]");
    }

    function find(dialog, selector) {
        return dialog.querySelector(selector);
    }

    function element(tag, className, text) {
        const node = document.createElement(tag);

        if (className) {
            node.className = className;
        }

        if (text !== undefined) {
            node.textContent = text;
        }

        return node;
    }

    function formatNumber(value) {
        return Number.isFinite(value) ? numberFormat.format(value) : "–";
    }

    function formatDate(isoDate) {
        const date = new Date(`${isoDate}T00:00:00Z`);

        return Number.isNaN(date.getTime()) ? "" : dateFormat.format(date);
    }

    function percentOf(part, total) {
        return total > 0 ? Math.round((part / total) * 100) : null;
    }

    function percentText(value) {
        return value === null ? "–" : `${value}\u00a0%`;
    }

    function trendText(current, previous) {
        if (previous === 0) {
            return current > 0 ? "Ny" : "–";
        }

        const change = Math.round(((current - previous) / previous) * 100);

        if (change === 0) {
            return "0\u00a0%";
        }

        return `${change > 0 ? "+" : "−"}${Math.abs(change)}\u00a0%`;
    }

    function showError(dialog, message, retry = false) {
        const error = find(dialog, "[data-stats-error]");

        error.textContent = message;
        error.hidden = !message;

        find(dialog, "[data-stats-retry]").hidden = !message || !retry;
    }

    function setStatus(dialog, message) {
        find(dialog, "[data-stats-status]").textContent = message;
    }

    function clearPanels(dialog) {
        for (const panel of dialog.querySelectorAll("[data-stats-panel]")) {
            panel.replaceChildren();
        }

        find(dialog, "[data-stats-footnote]").textContent = "";
    }

    function buildTable(columns, rows, label) {
        const table = element("table", "stats-table");
        table.setAttribute("aria-label", label);

        const head = element("thead");
        const headRow = element("tr");

        for (const column of columns) {
            const cell = element("th", column.numeric ? "num" : "", column.label);
            cell.scope = "col";
            headRow.append(cell);
        }

        head.append(headRow);

        const body = element("tbody");

        for (const row of rows) {
            const tr = element("tr");

            row.forEach((value, index) => {
                const cell = element("td", columns[index].numeric ? "num" : "");

                if (value instanceof Node) {
                    cell.append(value);
                } else {
                    cell.textContent = value;
                }

                tr.append(cell);
            });

            body.append(tr);
        }

        table.append(head, body);

        return table;
    }

    function card(label, value, note) {
        const node = element("div", "stats-card");

        node.append(
            element("span", "stats-card-label", label),
            element("strong", "stats-card-value", value),
            element("span", "stats-card-note", note)
        );

        return node;
    }

    function renderOverview(panel, overview) {
        panel.replaceChildren();

        const share = percentOf(overview.consentedPageViews, overview.pageViews);

        const cards = element("div", "stats-cards");

        cards.append(
            card(
                "Sidevisninger",
                formatNumber(overview.pageViews),
                "Alle besøgende undtagen robotter og dig selv."
            ),
            card(
                "Unikke besøgende",
                formatNumber(overview.uniqueVisitors),
                "Summen af hver dags unikke besøgende."
            ),
            card(
                "Har accepteret statistik",
                percentText(share),
                "Andel af sidevisningerne."
            )
        );

        panel.append(cards);

        panel.append(element(
            "p",
            "auth-hint stats-note",
            "Unikke besøgende og klik tæller kun besøgende, der har accepteret statistik-cookies. De tal er derfor et minimum."
        ));

        const days = overview.days;

        if (days.length === 0) {
            return;
        }

        const max = Math.max(1, ...days.map(day => day.pageViews));

        const chart = element("div", "stats-chart");
        chart.append(element("p", "stats-chart-title", "Sidevisninger pr. dag"));

        const bars = element("div", "stats-bars");
        bars.setAttribute("role", "img");
        bars.setAttribute("aria-label", "Sidevisninger pr. dag. Tallene står i tabellen nedenfor.");

        for (const day of days) {
            const bar = element("div", "stats-bar");

            const height = day.pageViews > 0
                ? Math.max(2, Math.round((day.pageViews / max) * 100))
                : 0;

            bar.style.height = `${height}%`;
            bar.title = `${formatDate(day.date)}: ${formatNumber(day.pageViews)} sidevisninger`;

            bars.append(bar);
        }

        const axis = element("div", "stats-axis");

        axis.append(
            element("span", "", formatDate(days[0].date)),
            element("span", "", formatDate(days[days.length - 1].date))
        );

        chart.append(bars, axis);
        panel.append(chart);

        const rows = [...days].reverse().map(day => [
            formatDate(day.date),
            formatNumber(day.pageViews),
            formatNumber(day.consentedPageViews),
            formatNumber(day.uniqueVisitors)
        ]);

        const wrap = element("div", "stats-table-wrap");

        wrap.append(buildTable(
            [
                { label: "Dato" },
                { label: "Sidevisninger", numeric: true },
                { label: "Med samtykke", numeric: true },
                { label: "Unikke besøgende", numeric: true }
            ],
            rows,
            "Besøg pr. dag"
        ));

        panel.append(wrap);
    }

    function renderContent(panel, content, kind, days) {
        panel.replaceChildren();

        const isRecipe = kind === "recipe";
        const noun = isRecipe ? "opskrift" : "blogindlæg";
        const basePath = isRecipe ? "/opskrift/" : "/blog/";

        panel.append(element(
            "p",
            "stats-totals",
            `${formatNumber(content.totalUniqueClicks)} unikke klik og ${formatNumber(content.totalViews)} visninger i alt`
        ));

        panel.append(element(
            "h3",
            "stats-heading",
            isRecipe ? "Mest populære opskrifter" : "Mest populære blogindlæg"
        ));

        if (content.top.length === 0) {
            panel.append(element("p", "auth-hint", "Der er endnu ingen tal for perioden."));
        } else {
            const rows = content.top.map((row, index) => {
                const link = element("a", "", row.title);
                link.href = basePath + encodeURIComponent(row.slug);

                return [
                    String(index + 1),
                    link,
                    formatNumber(row.uniqueClicks),
                    formatNumber(row.views),
                    percentText(percentOf(row.uniqueClicks, content.totalUniqueClicks)),
                    trendText(row.uniqueClicks, row.previousUniqueClicks)
                ];
            });

            const wrap = element("div", "stats-table-wrap");

            wrap.append(buildTable(
                [
                    { label: "#" },
                    { label: "Titel" },
                    { label: "Unikke klik", numeric: true },
                    { label: "Visninger", numeric: true },
                    { label: "Andel", numeric: true },
                    { label: "Udvikling", numeric: true }
                ],
                rows,
                isRecipe ? "Top opskrifter" : "Top blogindlæg"
            ));

            panel.append(wrap);
        }

        panel.append(element(
            "p",
            "auth-hint stats-note",
            `Et unikt klik tæller én besøgende én gang pr. dag pr. ${noun}: ser en besøgende ti forskellige, tæller det ti, og ser samme besøgende det samme ti gange, tæller det én. Kun besøgende, der har accepteret statistik-cookies, er med.`
        ));

        panel.append(element(
            "p",
            "auth-hint stats-note",
            `Udvikling sammenligner unikke klik med de foregående ${days} dage.`
        ));

        if (isRecipe) {
            panel.append(element(
                "p",
                "auth-hint stats-note",
                "Dine egne besøg som administrator tælles med i opskrifter."
            ));
        }
    }

    function renderCrawlers(panel, crawlers) {
        panel.replaceChildren();

        if (crawlers.length === 0) {
            panel.append(element("p", "auth-hint", "Ingen crawlere er registreret i perioden."));
        } else {
            const rows = crawlers.map(crawler => [
                crawler.name,
                kindNames[crawler.kind] || kindNames.Other,
                formatNumber(crawler.requests),
                formatDate(crawler.lastSeen)
            ]);

            const wrap = element("div", "stats-table-wrap");

            wrap.append(buildTable(
                [
                    { label: "Navn" },
                    { label: "Type" },
                    { label: "Anmodninger", numeric: true },
                    { label: "Sidst set" }
                ],
                rows,
                "Crawlere og søgemaskiner"
            ));

            panel.append(wrap);
        }

        panel.append(element(
            "p",
            "auth-hint stats-note",
            "Crawlere genkendes på det navn, de oplyser, og kan i princippet foregives. De tælles aldrig med i besøgstallene."
        ));
    }

    function isValid(data) {
        return !!data &&
            Array.isArray(data.overview?.days) &&
            Array.isArray(data.recipes?.top) &&
            Array.isArray(data.blog?.top) &&
            Array.isArray(data.crawlers);
    }

    function render(dialog, data) {
        find(dialog, "[data-stats-delay]").textContent = String(data.dataDelayMinutes);

        renderOverview(find(dialog, '[data-stats-panel="overview"]'), data.overview);
        renderContent(find(dialog, '[data-stats-panel="recipes"]'), data.recipes, "recipe", data.days);
        renderContent(find(dialog, '[data-stats-panel="blog"]'), data.blog, "blog", data.days);
        renderCrawlers(find(dialog, '[data-stats-panel="crawlers"]'), data.crawlers);

        find(dialog, "[data-stats-footnote]").textContent =
            `Periode: ${formatDate(data.from)} – ${formatDate(data.to)} (UTC). Hentet kl. ${timeFormat.format(new Date())}.`;
    }

    function syncPeriods(dialog) {
        for (const button of dialog.querySelectorAll("[data-stats-period]")) {
            button.setAttribute(
                "aria-pressed",
                String(Number(button.dataset.statsPeriod) === state.days)
            );
        }
    }

    function setTab(tab, focus = false) {
        const dialog = getDialog();

        if (!dialog || !validTabs.includes(tab)) {
            return;
        }

        state.tab = tab;

        for (const button of dialog.querySelectorAll("[data-stats-tab]")) {
            const selected = button.dataset.statsTab === tab;

            button.setAttribute("aria-selected", String(selected));
            button.tabIndex = selected ? 0 : -1;

            if (selected && focus) {
                button.focus();
            }
        }

        for (const panel of dialog.querySelectorAll("[data-stats-panel]")) {
            panel.hidden = panel.dataset.statsPanel !== tab;
        }
    }

    async function load() {
        const dialog = getDialog();

        if (!dialog) {
            return;
        }

        state.generation++;
        const generation = state.generation;

        if (state.controller) {
            state.controller.abort();
        }

        const controller = new AbortController();
        state.controller = controller;

        showError(dialog, "");
        setStatus(dialog, "Henter statistik…");
        dialog.setAttribute("aria-busy", "true");
        syncPeriods(dialog);

        try {
            const response = await fetch(`${endpoint}?days=${state.days}`, {
                method: "GET",
                credentials: "same-origin",
                cache: "no-store",
                headers: { Accept: "application/json" },
                signal: controller.signal
            });

            let body = null;

            try {
                body = await response.json();
            } catch {
                body = null;
            }

            if (generation !== state.generation) {
                return;
            }

            if (response.redirected) {
                clearPanels(dialog);
                setStatus(dialog, "");
                showError(dialog, deniedText);
                return;
            }

            if (!response.ok || !isValid(body)) {
                clearPanels(dialog);
                setStatus(dialog, "");

                showError(
                    dialog,
                    typeof body?.message === "string" ? body.message : unavailableText,
                    response.status !== 401 && response.status !== 403
                );

                return;
            }

            render(dialog, body);
            setStatus(dialog, "");
        } catch (error) {
            if (error?.name === "AbortError" || generation !== state.generation) {
                return;
            }

            clearPanels(dialog);
            setStatus(dialog, "");
            showError(dialog, unavailableText, true);
        } finally {
            if (generation === state.generation) {
                dialog.setAttribute("aria-busy", "false");

                if (state.controller === controller) {
                    state.controller = null;
                }
            }
        }
    }

    function openDialog(trigger) {
        const dialog = getDialog();

        if (!dialog) {
            return;
        }

        state.opener = trigger;
        trigger.closest("details")?.removeAttribute("open");

        if (!dialog.open) {
            dialog.showModal();
        }

        setTab(state.tab);
        load();
    }

    function handleClosed() {
        if (state.controller) {
            state.controller.abort();
            state.controller = null;
        }

        state.generation++;

        const target = state.opener && state.opener.offsetParent !== null
            ? state.opener
            : document.querySelector(".account-trigger");

        state.opener = null;
        target?.focus();
    }

    document.addEventListener("click", event => {
        const target = event.target instanceof Element ? event.target : null;

        if (!target) {
            return;
        }

        const opener = target.closest("[data-stats-open]");

        if (opener) {
            event.preventDefault();
            openDialog(opener);
            return;
        }

        const dialog = target.closest("[data-stats-dialog]");

        if (!dialog) {
            return;
        }

        // A click on the backdrop lands on the dialog element itself.
        if (target === dialog || target.closest("[data-stats-close]")) {
            dialog.close();
            return;
        }

        const period = target.closest("[data-stats-period]");

        if (period) {
            const days = Number(period.dataset.statsPeriod);

            if (validDays.has(days)) {
                state.days = days;
                load();
            }

            return;
        }

        const tab = target.closest("[data-stats-tab]");

        if (tab) {
            setTab(tab.dataset.statsTab);
            return;
        }

        if (target.closest("[data-stats-retry]")) {
            load();
        }
    });

    document.addEventListener("keydown", event => {
        const tab = event.target instanceof Element
            ? event.target.closest("[data-stats-tab]")
            : null;

        if (!tab) {
            return;
        }

        const index = validTabs.indexOf(tab.dataset.statsTab);
        let next = null;

        if (event.key === "ArrowRight") {
            next = validTabs[(index + 1) % validTabs.length];
        } else if (event.key === "ArrowLeft") {
            next = validTabs[(index - 1 + validTabs.length) % validTabs.length];
        } else if (event.key === "Home") {
            next = validTabs[0];
        } else if (event.key === "End") {
            next = validTabs[validTabs.length - 1];
        }

        if (next) {
            event.preventDefault();
            setTab(next, true);
        }
    });

    // The close event does not bubble, so it is caught in the capture phase.
    document.addEventListener("close", event => {
        if (event.target instanceof Element && event.target.matches("[data-stats-dialog]")) {
            handleClosed();
        }
    }, true);
})();
