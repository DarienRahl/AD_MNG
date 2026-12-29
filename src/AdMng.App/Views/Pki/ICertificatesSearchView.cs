namespace AdMng.App.Views.Pki;

/// <summary>A page view of the <i>Certyfikaty</i> window with a search or filter box: Ctrl+F moves the keyboard to it.</summary>
internal interface ICertificatesSearchView
{
    /// <summary>Moves the keyboard to the page's search box and selects its text; false when the page has none right now.</summary>
    bool FocusSearch();
}
