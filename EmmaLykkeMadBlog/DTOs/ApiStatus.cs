namespace EmmaLykkeMadBlog.DTOs;

// What a page needs to know about a call to the API. Pages switch on this and never catch exceptions.
public enum ApiStatus
{
    Ok,
    NotFound,
    Unavailable,
    Invalid,   // the API refused the input (400); the error codes are in ApiResponse.Errors
    Denied     // not logged in, or not the admin (401, 403)
}