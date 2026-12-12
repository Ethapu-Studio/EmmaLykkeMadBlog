namespace EmmaLykkeMadBlog.Utility.Models;

public enum BlogRevisionState
{
    Draft = 0,
    Published = 1
}

public enum BlogBlockType
{
    Text = 1,
    Heading = 2,
    Image = 3,
    TextAndImage = 4,
    Gallery = 5,
    Recipe = 6,
    Article = 7,
    Highlight = 8,
    Table = 9,
    Sources = 10,
    Divider = 11
}

public enum BlogImageFormat
{
    Landscape = 1,
    Wide = 2,
    Square = 3,
    Portrait = 4
}
