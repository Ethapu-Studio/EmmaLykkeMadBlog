namespace EmmaLykkeMadBlog.Services;

// Danish wording for the API's error codes. The API sends codes only, so all wording lives here.
public static class AdminRecipeErrorTexts
{
    public static string Danish(string field, string code)
    {
        if (field == "Ingredients" && code == "required") return "Tilføj mindst én ingrediens.";
        if (field == "Steps" && code == "required") return "Tilføj mindst ét trin.";
        if (field == "Tips" && code == "too_many") return "Der er for mange tips.";
        if (code == "too_many") return field == "Steps" ? "Der er for mange trin." : "Der er for mange ingredienser.";
        if (field == "CategorySlug") return "Vælg en kategori.";
        if (field.EndsWith(".Amount") && code == "required") return "Angiv en mængde til enheden.";
        if (field.EndsWith(".Unit")) return "Vælg en enhed fra listen.";
                if (field == "ImageAlt" && code == "required") return "Beskriv billedet kort.";
        
        if (field == "Image")
            return code switch
            {
                "invalid_image" => "Filen kan ikke bruges som billede. Vælg en JPEG-, PNG- eller WebP-fil.",
                "image_too_small" => "Billedet er for lille. Brug et billede på mindst 1600 × 1200 pixels (efter beskæring til 4:3).",
                "image_too_large" => "Billedet har for mange pixels. Vælg et mindre billede.",
                "image_bad_shape" => "Billedet er for smalt eller for bredt. Vælg et billede med et mere almindeligt format.",
                "too_large" => "Filen er for stor. Den må højst fylde 50 MB.",
                "alt_required" => "Tilføj en billedbeskrivelse, og vælg billedet igen.",
                "too_many_images" => "Du kan højst tilføje 10 billeder.",
                "invalid_gallery" => "Kontrollér billederne og deres beskrivelser. Vælg eventuelle nye billeder igen.",
                "gallery_changed" => "Billederne er blevet ændret. Genindlæs siden.",
                "invalid_crop" => "Beskæringen er ugyldig. Beskær billedet igen.",
                "source_unavailable" => "Det oprindelige billede er ikke længere tilgængeligt. Tilføj originalbilledet igen.",
                "gallery_capacity" => "Gem fjernelsen af gamle billeder, før du tilføjer nye billeder.",
                "unavailable" => "Billedet kunne ikke gemmes lige nu. Prøv igen om lidt.",
                _ => "Billedet kunne ikke bruges."
            };

        return code switch
        {
            "required" => "Skal udfyldes.",
            "too_long" => "Teksten er for lang.",
            "out_of_range" => "Tallet er uden for det tilladte område.",
            "number" => "Skriv et tal, for eksempel 2 eller 1,5.",
            _ => "Ugyldig værdi."
        };
    }
}
