using System.Globalization;
using System.Text;

namespace MelTime.Core.Impression;

/// <summary>
/// Ecriture directe d'un PDF, sans dependance externe.
///
/// Le besoin est modeste : du texte, des traits et des rectangles sur une page
/// A4 paysage. Plutot que d'ajouter une bibliotheque, le fichier est compose a
/// la main, ce qui le rend identique sur Windows et sur Android, et supprime
/// toute question de licence.
///
/// Les coordonnees sont exprimees depuis le coin superieur gauche, comme dans
/// une interface : la conversion vers l'origine du PDF (en bas a gauche) est
/// faite ici.
/// </summary>
public sealed class PdfSimple
{
    /// <summary>Largeur d'une page A4 paysage, en points (297 mm).</summary>
    public const double Largeur = 842;

    /// <summary>Hauteur d'une page A4 paysage, en points (210 mm).</summary>
    public const double Hauteur = 595;

    private readonly StringBuilder _contenu = new();

    /// <summary>Dessine un rectangle, rempli ou seulement contourne.</summary>
    public void Rectangle(double x, double y, double largeur, double hauteur, double gris, double epaisseur = 0)
    {
        var bas = Hauteur - y - hauteur;

        _contenu.Append(Nombre(gris)).Append(" g ")
                .Append(Nombre(x)).Append(' ').Append(Nombre(bas)).Append(' ')
                .Append(Nombre(largeur)).Append(' ').Append(Nombre(hauteur)).Append(" re ");

        _contenu.AppendLine(epaisseur > 0 ? $"{Nombre(epaisseur)} w S" : "f");
        _contenu.AppendLine("0 g");
    }

    /// <summary>Trace un trait horizontal.</summary>
    public void Trait(double x, double y, double largeur, double epaisseur = 0.5, double gris = 0)
    {
        var bas = Hauteur - y;

        _contenu.AppendLine(
            $"{Nombre(gris)} G {Nombre(epaisseur)} w {Nombre(x)} {Nombre(bas)} m "
            + $"{Nombre(x + largeur)} {Nombre(bas)} l S 0 G");
    }

    /// <summary>
    /// Ecrit un texte. L'alignement vaut 0 pour la gauche, 1 pour le centre,
    /// 2 pour la droite.
    /// </summary>
    public void Texte(
        double x,
        double y,
        string texte,
        double taille = 10,
        bool gras = false,
        int alignement = 0,
        double gris = 0)
    {
        if (string.IsNullOrEmpty(texte))
        {
            return;
        }

        var largeur = LargeurTexte(texte, taille, gras);

        var origine = alignement switch
        {
            1 => x - largeur / 2,
            2 => x - largeur,
            _ => x
        };

        var police = gras ? "/F2" : "/F1";
        var bas = Hauteur - y - taille;

        _contenu.AppendLine(
            $"BT {Nombre(gris)} g {police} {Nombre(taille)} Tf "
            + $"{Nombre(origine)} {Nombre(bas)} Td ({Echapper(texte)}) Tj ET 0 g");
    }

    /// <summary>Largeur approximative d'un texte, suffisante pour aligner.</summary>
    public static double LargeurTexte(string texte, double taille, bool gras = false)
    {
        var unites = 0.0;

        foreach (var caractere in texte)
        {
            unites += caractere switch
            {
                ' ' => 278,
                >= '0' and <= '9' => 556,
                '.' or ',' or ':' or ';' or '/' or '-' or '(' or ')' => 333,
                _ => char.IsUpper(caractere) ? 667 : 556
            };
        }

        var largeur = unites / 1000.0 * taille;
        return gras ? largeur * 1.04 : largeur;
    }

    /// <summary>Assemble le fichier PDF complet.</summary>
    public byte[] Rendre()
    {
        var flux = Encoding.Latin1.GetBytes(_contenu.ToString());

        using var sortie = new MemoryStream();
        var decalages = new List<long>();

        void Ecrire(string texte) => sortie.Write(Encoding.ASCII.GetBytes(texte));

        Ecrire("%PDF-1.4\n");

        // 1 : catalogue, 2 : arbre des pages, 3 : la page, 4 : son contenu,
        // 5 et 6 : les deux polices.
        decalages.Add(sortie.Position);
        Ecrire("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

        decalages.Add(sortie.Position);
        Ecrire("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");

        decalages.Add(sortie.Position);
        Ecrire(
            "3 0 obj\n<< /Type /Page /Parent 2 0 R "
            + $"/MediaBox [0 0 {Nombre(Largeur)} {Nombre(Hauteur)}] "
            + "/Resources << /Font << /F1 5 0 R /F2 6 0 R >> >> "
            + "/Contents 4 0 R >>\nendobj\n");

        decalages.Add(sortie.Position);
        Ecrire($"4 0 obj\n<< /Length {flux.Length} >>\nstream\n");
        sortie.Write(flux);
        Ecrire("\nendstream\nendobj\n");

        decalages.Add(sortie.Position);
        Ecrire("5 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica "
               + "/Encoding /WinAnsiEncoding >>\nendobj\n");

        decalages.Add(sortie.Position);
        Ecrire("6 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold "
               + "/Encoding /WinAnsiEncoding >>\nendobj\n");

        var debutTable = sortie.Position;
        Ecrire("xref\n0 7\n0000000000 65535 f \n");

        foreach (var decalage in decalages)
        {
            Ecrire($"{decalage:D10} 00000 n \n");
        }

        Ecrire($"trailer\n<< /Size 7 /Root 1 0 R >>\nstartxref\n{debutTable}\n%%EOF\n");

        return sortie.ToArray();
    }

    private static string Nombre(double valeur) =>
        valeur.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>
    /// Met un texte entre parentheses pour le PDF, en echangeant les quelques
    /// caracteres qui y sont reserves.
    /// </summary>
    private static string Echapper(string texte)
    {
        var resultat = new StringBuilder(texte.Length + 8);

        foreach (var caractere in texte)
        {
            switch (caractere)
            {
                case '(':
                    resultat.Append("\\(");
                    break;

                case ')':
                    resultat.Append("\\)");
                    break;

                case '\\':
                    resultat.Append("\\\\");
                    break;

                // WinAnsiEncoding place ces caracteres au-dela de la plage
                // Latin-1 : on les remplace par leur position exacte dans ce
                // codage, faute de quoi ils s'afficheraient de travers.
                case '€':
                    resultat.Append('\u0080');
                    break;

                case '‚':
                    resultat.Append('\u0082');
                    break;

                case 'œ':
                    resultat.Append('\u009C');
                    break;

                case 'Œ':
                    resultat.Append('\u008C');
                    break;

                case '’':
                    resultat.Append('\u0092');
                    break;

                case '‘':
                    resultat.Append('\u0091');
                    break;

                case '“':
                    resultat.Append('\u0093');
                    break;

                case '”':
                    resultat.Append('\u0094');
                    break;

                case '–':
                    resultat.Append('\u0096');
                    break;

                case '—':
                    resultat.Append('\u0097');
                    break;

                default:
                    resultat.Append(caractere < 256 ? caractere : '?');
                    break;
            }
        }

        return resultat.ToString();
    }
}
