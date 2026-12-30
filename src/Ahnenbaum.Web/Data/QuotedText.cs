namespace Ahnenbaum.Web.Data;

/// <summary>Puts names and typed texts into the quotation marks of the UI language: “Opa” in English and Danish, „Opa“ in German.</summary>
public static class QuotedText
{
    /// <summary>The quotation marks; translated like all UI texts.</summary>
    public const string TextKey = "“{0}”";

    public static string Quote(string text) => GenealogyDate.Texts[TextKey, text];
}
