(() => {
    "use strict";

    // Hearts post to /favoriter/{slug}. With JavaScript the heart changes at once and the request runs in the
    // background; if it fails the heart goes back. Without JavaScript the same form is a normal post and redirect.
    const busy = new WeakSet();
    let live = null;

    function announce(message) {
        if (!live) {
            live = document.createElement("div");
            live.setAttribute("role", "status");
            live.setAttribute("aria-live", "polite");
            Object.assign(live.style, {
                position: "absolute",
                width: "1px",
                height: "1px",
                margin: "-1px",
                padding: "0",
                border: "0",
                overflow: "hidden",
                clip: "rect(0 0 0 0)",
                whiteSpace: "nowrap"
            });
            document.body.appendChild(live);
        }

        live.textContent = "";
        window.setTimeout(() => { live.textContent = message; }, 50);
    }

    // "on" means the recipe is a favorite. The hidden field always holds the state the NEXT press asks for.
    function setState(form, on) {
        const button = form.querySelector("[data-fav-button]");
        const next = form.querySelector("[data-fav-state]");

        if (button) button.setAttribute("aria-pressed", on ? "true" : "false");
        if (next) next.value = on ? "off" : "on";
    }

    // The same recipe can appear twice on a page (popular and latest). Keep every heart for it in step.
    function setAllFor(action, on) {
        document.querySelectorAll("form[data-fav-form]").forEach(other => {
            if (other.action === action) setState(other, on);
        });
    }

    document.addEventListener("submit", async event => {
        const form = event.target;

        if (!(form instanceof HTMLFormElement) || !form.hasAttribute("data-fav-form")) return;
        if (typeof window.fetch !== "function" || typeof FormData !== "function") return;

        const next = form.querySelector("[data-fav-state]");
        if (!next) return;

        event.preventDefault();
        if (busy.has(form)) return;

        const wantOn = next.value === "on";
        const action = form.action;
        const body = new FormData(form); // read before the heart changes, so it holds the state being asked for

        busy.add(form);
        setAllFor(action, wantOn);

        let succeeded = false;
        let signedOut = false;

        try {
            const response = await fetch(action, {
                method: "POST",
                body,
                headers: { Accept: "application/json" },
                credentials: "same-origin"
            });

            succeeded = response.ok;
            signedOut = response.status === 401;
        } catch {
            // Network problem: handled below like any other failure.
        } finally {
            busy.delete(form);
        }

        if (succeeded) {
            announce(wantOn ? "Gemt som favorit." : "Fjernet fra favoritter.");
            return;
        }

        setAllFor(action, !wantOn);

        if (signedOut) {
            // The login has expired. The login popup opens on this code.
            window.location.assign(window.location.pathname + "?auth=required");
            return;
        }

        announce("Favoritten kunne ikke gemmes. Prøv igen.");
    });
})();
