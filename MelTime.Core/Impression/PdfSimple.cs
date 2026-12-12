using System.Globalization;
using System.Text;

namespace MelTime.Core.Impression;

/// <summary>Couleur d'un element du document, en niveaux rouge, vert, bleu.</summary>
public readonly record struct Couleur(byte R, byte G, byte B)
{
    /// <summary>Texte courant : presque noir, moins dur que le noir pur.</summary>
    public static readonly Couleur Texte = new(32, 32, 32);

    /// <summary>Texte secondaire : legendes, mentions discretes.</summary>
    public static readonly Couleur TexteSecondaire = new(90, 100, 110);

    /// <summary>Bleu profond de l'habillage MelTime.</summary>
    public static readonly Couleur BleuNuit = new(11, 79, 122);

    /// <summary>Bleu d'accent, celui des liens et des valeurs actives.</summary>
    public static readonly Couleur BleuAccent = new(0, 120, 212);

    /// <summary>Fond bleute tres clair, pour les en-tetes de colonnes.</summary>
    public static readonly Couleur BleuClair = new(232, 241, 251);

    /// <summary>Bleu pale des lignes alternees.</summary>
    public static readonly Couleur LigneAlternee = new(247, 250, 253);

    /// <summary>Filet de separation.</summary>
    public static readonly Couleur Filet = new(200, 210, 220);

    /// <summary>Rouge des arrets de travail.</summary>
    public static readonly Couleur Rouge = new(198, 40, 40);

    /// <summary>Ambre de la solidarite, assombri pour rester lisible sur papier.</summary>
    public static readonly Couleur Ambre = new(178, 106, 0);

    /// <summary>Violet des jours feries.</summary>
    public static readonly Couleur Violet = new(106, 27, 154);

    /// <summary>Gris des valeurs absentes.</summary>
    public static readonly Couleur Gris = new(150, 160, 172);

    /// <summary>Fond des encadres de totaux.</summary>
    public static readonly Couleur FondTotaux = new(244, 247, 250);
}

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

    /// <summary>Dessine un rectangle plein.</summary>
    public void Rectangle(double x, double y, double largeur, double hauteur, Couleur couleur)
    {
        var bas = Hauteur - y - hauteur;

        _contenu.AppendLine(
            $"{Rvb(couleur)} rg {Nombre(x)} {Nombre(bas)} "
            + $"{Nombre(largeur)} {Nombre(hauteur)} re f");
    }

    /// <summary>Trace le contour d'un rectangle.</summary>
    public void Cadre(double x, double y, double largeur, double hauteur, double epaisseur, Couleur couleur)
    {
        var bas = Hauteur - y - hauteur;

        _contenu.AppendLine(
            $"{Rvb(couleur)} RG {Nombre(epaisseur)} w {Nombre(x)} {Nombre(bas)} "
            + $"{Nombre(largeur)} {Nombre(hauteur)} re S");
    }

    /// <summary>Trace un trait horizontal.</summary>
    public void Trait(double x, double y, double largeur, double epaisseur, Couleur couleur)
    {
        var bas = Hauteur - y;

        _contenu.AppendLine(
            $"{Rvb(couleur)} RG {Nombre(epaisseur)} w {Nombre(x)} {Nombre(bas)} m "
            + $"{Nombre(x + largeur)} {Nombre(bas)} l S");
    }

    /// <summary>Trace un trait vertical.</summary>
    public void TraitVertical(double x, double y, double hauteur, double epaisseur, Couleur couleur)
    {
        var haut = Hauteur - y;

        _contenu.AppendLine(
            $"{Rvb(couleur)} RG {Nombre(epaisseur)} w {Nombre(x)} {Nombre(haut)} m "
            + $"{Nombre(x)} {Nombre(haut - hauteur)} l S");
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
        Couleur? couleur = null)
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
            $"BT {Rvb(couleur ?? Couleur.Texte)} rg {police} {Nombre(taille)} Tf "
            + $"{Nombre(origine)} {Nombre(bas)} Td ({Echapper(texte)}) Tj ET");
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
            + $"/CropBox [0 0 {Nombre(Largeur)} {Nombre(Hauteur)}] "
            + "/Rotate 0 "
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

    /// <summary>Triplet de composantes, echelle 0 a 1, comme l'attend le PDF.</summary>
    private static string Rvb(Couleur couleur) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{couleur.R / 255.0:0.###} {couleur.G / 255.0:0.###} {couleur.B / 255.0:0.###}");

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
