namespace EmmaLykkeMadBlog.Services;

// Danish wording for the API's error codes. The API sends codes only, so all wording lives here.
public static class AdminRecipeErrorTexts
{
    public static string Danish(string field, string code)
    {
        if (field == "Ingredients" && code == "required") return "Tilføj mindst én ingrediens.";
        if (field == "Steps" && code == "required") return "Tilføj mindst ét trin.";
        if (code == "too_many") return field == "Steps" ? "Der er for mange trin." : "Der er for mange ingredienser.";
        if (field == "CategorySlug") return "Vælg en kategori.";
        if (field.EndsWith(".Amount") && code == "required") return "Angiv en mængde til enheden.";
        if (field.EndsWith(".Unit")) return "Vælg en enhed fra listen.";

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