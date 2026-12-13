using System.Globalization;
using System.Text;
using ClosedXML.Excel;

namespace TechStore.Services;

/// <summary>Une feuille Excel : en-têtes, lignes et format de chaque colonne.</summary>
public record FeuilleExcel(string Nom, string[] Entetes, IEnumerable<object?[]> Lignes, FormatColonne[]? Formats = null);

public enum FormatColonne { Texte, Entier, Mad, Pourcentage, Date }

/// <summary>Export .xlsx (ClosedXML, licence MIT) et lecture des fichiers d'import (.xlsx ou .csv).</summary>
public static class Tableur
{
    public const string TypeXlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public static byte[] Classeur(params FeuilleExcel[] feuilles)
    {
        using var wb = new XLWorkbook();
        foreach (var f in feuilles)
        {
            var ws = wb.Worksheets.Add(f.Nom.Length > 31 ? f.Nom[..31] : f.Nom);
            for (var c = 0; c < f.Entetes.Length; c++) ws.Cell(1, c + 1).Value = f.Entetes[c];
            var entete = ws.Range(1, 1, 1, f.Entetes.Length);
            entete.Style.Font.Bold = true;
            entete.Style.Fill.BackgroundColor = XLColor.FromHtml("#0E2A1F");
            entete.Style.Font.FontColor = XLColor.White;

            var r = 2;
            foreach (var ligne in f.Lignes)
            {
                for (var c = 0; c < ligne.Length && c < f.Entetes.Length; c++)
                {
                    var cell = ws.Cell(r, c + 1);
                    switch (ligne[c])
                    {
                        case null: break;
                        case decimal d: cell.Value = d; break;
                        case int i: cell.Value = i; break;
                        case long l: cell.Value = l; break;
                        case double db: cell.Value = db; break;
                        case bool b: cell.Value = b ? "Oui" : "Non"; break;
                        case DateTime dt: cell.Value = dt; break;
                        default: cell.Value = ligne[c]!.ToString(); break;
                    }
                }
                r++;
            }
            if (f.Formats is not null)
                for (var c = 0; c < f.Formats.Length; c++)
                {
                    var col = ws.Column(c + 1).Style.NumberFormat;
                    switch (f.Formats[c])
                    {
                        case FormatColonne.Mad: col.Format = "#,##0.00 \"MAD\""; break;
                        case FormatColonne.Entier: col.Format = "#,##0"; break;
                        case FormatColonne.Pourcentage: col.Format = "0.0%"; break;
                        case FormatColonne.Date: col.Format = "dd/mm/yyyy hh:mm"; break;
                    }
                }
            ws.SheetView.FreezeRows(1);
            if (r > 2) ws.Range(1, 1, r - 1, f.Entetes.Length).SetAutoFilter();
            ws.Columns(1, f.Entetes.Length).AdjustToContents(1, Math.Min(r, 200), 8, 60);
        }
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    /// <summary>Lit la première feuille d'un .xlsx ou un .csv (séparateur « ; » ou « , »). Clés = en-têtes normalisés.</summary>
    public static List<Dictionary<string, string>> Lire(Stream flux, string nomFichier)
    {
        var lignes = Path.GetExtension(nomFichier).Equals(".xlsx", StringComparison.OrdinalIgnoreCase)
            ? LireXlsx(flux) : LireCsv(flux);
        if (lignes.Count == 0) return new();
        var entetes = lignes[0].Select(Normaliser).ToArray();
        return lignes.Skip(1)
            .Where(l => l.Any(v => !string.IsNullOrWhiteSpace(v)))
            .Select(l => entetes.Select((e, i) => (e, v: i < l.Count ? l[i].Trim() : ""))
                .Where(x => x.e.Length > 0)
                .GroupBy(x => x.e).ToDictionary(g => g.Key, g => g.First().v))
            .ToList();
    }

    /// <summary>« Prix promo (MAD) » → « prixpromomad » : tolère accents, espaces et majuscules.</summary>
    public static string Normaliser(string s)
    {
        var d = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var ch in d)
            if (char.IsLetterOrDigit(ch) && CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                sb.Append(char.ToLowerInvariant(ch));
        return sb.ToString();
    }

    public static bool EssayerDecimal(string s, out decimal v)
    {
        s = s.Replace("MAD", "", StringComparison.OrdinalIgnoreCase).Replace(" ", "").Replace(" ", "").Replace(" ", "");
        if (s.Count(c => c is ',' or '.') == 1) s = s.Replace(',', '.');
        return decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out v);
    }

    private static List<List<string>> LireXlsx(Stream flux)
    {
        using var wb = new XLWorkbook(flux);
        var ws = wb.Worksheets.First();
        var plage = ws.RangeUsed();
        if (plage is null) return new();
        return plage.Rows().Take(5001).Select(r => r.Cells().Select(c => c.GetFormattedString()).ToList()).ToList();
    }

    private static List<List<string>> LireCsv(Stream flux)
    {
        using var lecteur = new StreamReader(flux, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var texte = lecteur.ReadToEnd();
        var premiere = texte.Split('\n', 2)[0];
        var sep = premiere.Count(c => c == ';') >= premiere.Count(c => c == ',') ? ';' : ',';

        var lignes = new List<List<string>>();
        var champ = new StringBuilder();
        var courante = new List<string>();
        var guillemets = false;
        for (var i = 0; i < texte.Length; i++)
        {
            var ch = texte[i];
            if (guillemets)
            {
                if (ch == '"' && i + 1 < texte.Length && texte[i + 1] == '"') { champ.Append('"'); i++; }
                else if (ch == '"') guillemets = false;
                else champ.Append(ch);
            }
            else if (ch == '"') guillemets = true;
            else if (ch == sep) { courante.Add(champ.ToString()); champ.Clear(); }
            else if (ch == '\n' || ch == '\r')
            {
                if (ch == '\r' && i + 1 < texte.Length && texte[i + 1] == '\n') i++;
                courante.Add(champ.ToString()); champ.Clear();
                lignes.Add(courante); courante = new();
                if (lignes.Count > 5001) break;
            }
            else champ.Append(ch);
        }
        if (champ.Length > 0 || courante.Count > 0) { courante.Add(champ.ToString()); lignes.Add(courante); }
        return lignes;
    }
}
