namespace EmmaLykkeMadBlog.Services.Interfaces;

// Which recipes the current visitor has favorited, for the current request only.
public interface IFavoriteState
{
    // True when the visitor is signed in. Only then can a heart be pressed.
    bool IsSignedIn { get; }

    // The visitor's favorite recipe slugs. Empty when signed out or when the API cannot be reached.
    Task<IReadOnlySet<string>> GetSlugsAsync();
}
