(() => {
    "use strict";

    const initialized = new WeakSet();
    const root = document.documentElement;
    const valid = value => /^#[0-9a-f]{6}$/i.test(value);

    function luminance(hex) {
        const channels = [1, 3, 5].map(index => {
            const c = parseInt(hex.slice(index, index + 2), 16) / 255;

            return c <= 0.04045
                ? c / 12.92
                : Math.pow((c + 0.055) / 1.055, 2.4);
        });

        return channels[0] * 0.2126 +
               channels[1] * 0.7152 +
               channels[2] * 0.0722;
    }

    function contrast(a, b) {
        const x = luminance(a);
        const y = luminance(b);

        return (Math.max(x, y) + 0.05) /
               (Math.min(x, y) + 0.05);
    }

    function initialize(dialog) {
        if (initialized.has(dialog)) return;

        initialized.add(dialog);

        const form = dialog.querySelector("[data-design-form]");
        const error = dialog.querySelector("[data-design-error]");
        const save = dialog.querySelector("[data-design-save]");
        const status = dialog.querySelector("[data-design-status]");

        const rows = [...dialog.querySelectorAll("[data-design-color]")]
            .map(row => ({
                variable: row.dataset.variable,
                fallback: row.dataset.default,
                picker: row.querySelector("[data-design-picker]"),
                hex: row.querySelector("[data-design-hex]")
            }));

        let original = [];
        let busy = false;

        function showError(message) {
            error.textContent = message;
            error.hidden = !message;
        }

        function setValue(row, value) {
            row.hex.value = value;
            row.picker.value = value;

            root.style.setProperty(row.variable, value);
        }

        function validate() {
            if (!rows.every(row => valid(row.hex.value))) {
                showError("Indtast gyldige HEX-farver.");
                save.disabled = true;
                return false;
            }

            const values = Object.fromEntries(
                rows.map(row => [row.hex.name, row.hex.value])
            );

            const backgrounds = [
                values.HeaderBackground,
                values.PageBackground,
                values.Surface
            ];

            const accessible = backgrounds.every(background =>
                contrast(values.Primary, background) >= 4.5 &&
                contrast(values.Muted, background) >= 4.5 &&
                contrast("#2b2b28", background) >= 4.5
            ) &&
                contrast("#ffffff", values.Primary) >= 4.5 &&
                contrast("#ffffff", values.PrimaryHover) >= 4.5;

            showError(accessible
                ? ""
                : "Farverne har ikke tilstrækkelig kontrast.");

            save.disabled = busy || !accessible;

            return accessible;
        }

        function restore() {
            rows.forEach((row, index) => {
                if (original[index]) {
                    setValue(row, original[index]);
                }
            });
        }

        function close() {
            if (busy) return;

            restore();
            dialog.close();
        }

        dialog.addEventListener("design-open", () => {
            const computed = getComputedStyle(root);

            original = rows.map(row => {
                const value = computed
                    .getPropertyValue(row.variable)
                    .trim();

                return valid(value) ? value : row.hex.value;
            });

            restore();
            status.textContent = "";
            validate();
        });

        rows.forEach(row => {
            row.picker.addEventListener("input", () => {
                setValue(row, row.picker.value);
                status.textContent = "";
                validate();
            });

            row.hex.addEventListener("input", () => {
                if (valid(row.hex.value)) {
                    row.picker.value = row.hex.value;

                    root.style.setProperty(
                        row.variable, row.hex.value);
                }

                status.textContent = "";
                validate();
            });
        });

        dialog.querySelectorAll("[data-design-close]")
            .forEach(button =>
                button.addEventListener("click", close));

        dialog.addEventListener("cancel", event => {
            event.preventDefault();
            close();
        });

        dialog.addEventListener("close", restore);

        dialog.querySelector("[data-design-reset]")
            .addEventListener("click", () => {
                rows.forEach(row =>
                    setValue(row, row.fallback));

                status.textContent = "";
                validate();
            });

        form.addEventListener("submit", async event => {
            event.preventDefault();

            if (busy || !validate()) return;

            const data = new FormData(form);

            busy = true;
            save.disabled = true;
            status.textContent = "Gemmer farver...";

            const controls = [...dialog.querySelectorAll(
                "input, button"
            )];

            const disabled = controls.map(control =>
                control.disabled);

            controls.forEach(control =>
                control.disabled = true);

            try {
                const response = await fetch(form.action, {
                    method: "POST",
                    body: data,
                    credentials: "same-origin",
                    redirect: "error",
                    cache: "no-store"
                });

                if (response.status !== 204) {
                    let message = "Farverne kunne ikke gemmes.";

                    try {
                        const result = await response.json();

                        if (typeof result.message === "string")
                            message = result.message;
                    } catch {
                        // Use the generic error.
                    }

                    throw new Error(message);
                }

                original = rows.map(row => row.hex.value);

                status.textContent = "Farverne er gemt.";

                busy = false;
                dialog.close();

                window.location.reload();

            } catch (exception) {
                status.textContent = "";
                showError(exception.message ||
                    "Farverne kunne ikke gemmes.");
            } finally {
                busy = false;

                controls.forEach((control, index) =>
                    control.disabled = disabled[index]);

                save.disabled = false;
            }
        });
    }

    document.addEventListener("click", event => {
        const trigger = event.target.closest("[data-design-open]");

        if (!trigger) return;

        const dialog = document.querySelector("[data-design-dialog]");

        if (!dialog || dialog.open) return;

        event.preventDefault();

        initialize(dialog);

        const account = trigger.closest("details");

        if (account) account.open = false;

        dialog.dispatchEvent(new Event("design-open"));
        dialog.showModal();
    });
})();
