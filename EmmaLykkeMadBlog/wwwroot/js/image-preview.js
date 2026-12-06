// Shows the picture chosen in the admin recipe form before it is saved.
// It only reads the file on the visitor's own computer: nothing is sent anywhere. The server still checks everything.
(function () {
    var currentUrl = null;

    document.addEventListener("change", function (event) {
        var input = event.target;
        if (!(input instanceof HTMLInputElement) || input.type !== "file" || input.name !== "ImageFile") return;

        var box = document.querySelector("[data-image-preview]");
        if (!box) return;

        var image = box.querySelector("img");
        var note = box.querySelector("[data-image-preview-note]");

        if (currentUrl) {
            URL.revokeObjectURL(currentUrl);
            currentUrl = null;
        }
        image.removeAttribute("src");
        image.hidden = false;
        note.hidden = true;

        var file = input.files && input.files[0];
        if (!file) {
            box.hidden = true;
            return;
        }

        box.hidden = false;

        var maxBytes = parseInt(box.getAttribute("data-max-bytes"), 10);
        if (maxBytes && file.size > maxBytes) {
            image.hidden = true;
            note.hidden = false;
            return;
        }

        currentUrl = URL.createObjectURL(file);
        image.src = currentUrl;
    });

    // A file the browser cannot show (not a picture): hide the preview. The server explains after saving.
    document.addEventListener("error", function (event) {
        var image = event.target;
        if (image instanceof HTMLImageElement && image.closest("[data-image-preview]")) image.hidden = true;
    }, true);
})();