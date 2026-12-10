using System.Globalization;
using MelTime.Core.Agenda;
using MelTime.Core.Api;

namespace MelTime.Core.Impression;

/// <summary>
/// Feuille de temps d'une semaine, prete a imprimer.
///
/// Une page A4 paysage : l'en-tete rappelle qui, quelle semaine et quel
/// contrat ; le tableau porte les sept journees ; le bas rassemble les totaux
/// et, si les tarifs sont renseignes, les montants brut et net.
///
/// Aucune signature : le document sert a verifier et a archiver, pas a etre
/// signe. Les montants sont facultatifs : sans tarifs saisis, le PDF reste
/// utilisable.
/// </summary>
public static class FeuilleSemainePdf
{
    private const double Marge = 40;
    private const double HauteurEntete = 22;
    private const double HauteurLigne = 24;

    private static readonly string[] NomsJours =
    {
        "Lundi", "Mardi", "Mercredi", "Jeudi", "Vendredi", "Samedi", "Dimanche"
    };

    /// <summary>Largeur des sept colonnes du tableau, en points.</summary>
    private static readonly double[] Colonnes = { 95, 105, 85, 145, 85, 95, 152 };

    /// <summary>
    /// Compose le document. Les montants peuvent etre nuls : la ligne
    /// correspondante est alors omise.
    /// </summary>
    public static byte[] Generer(
        SemaineApi semaine,
        string nomClient,
        decimal? brut = null,
        decimal? net = null,
        string? version = null)
    {
        ArgumentNullException.ThrowIfNull(semaine);

        var pdf = new PdfSimple();

        DessinerEntete(pdf, semaine, nomClient);
        var bas = DessinerTableau(pdf, semaine);
        DessinerTotaux(pdf, semaine, bas, brut, net);
        DessinerPied(pdf, version);

        return pdf.Rendre();
    }

    private static void DessinerEntete(PdfSimple pdf, SemaineApi semaine, string nomClient)
    {
        pdf.Texte(Marge, 42, "Feuille de temps", 20, gras: true);

        if (!string.IsNullOrWhiteSpace(nomClient))
        {
            pdf.Texte(PdfSimple.Largeur - Marge, 44, nomClient, 14, gras: true, alignement: 2);
        }

        var du = semaine.Jours.FirstOrDefault()?.Date ?? semaine.Lundi;
        var au = semaine.Jours.LastOrDefault()?.Date ?? semaine.Lundi;

        var contrat = TimeSpan.FromMinutes(semaine.ContratHebdomadaireMinutes);

        var sousTitre =
            $"Semaine {semaine.Numero}  ·  du {EnDate(du)} au {EnDate(au)}"
            + $"  ·  contrat {Durees.Formater(contrat)}";

        pdf.Texte(Marge, 70, sousTitre, 11, gris: 0.35);
        pdf.Trait(Marge, 86, PdfSimple.Largeur - 2 * Marge, 0.8, 0.6);
    }

    /// <summary>Dessine le tableau des jours et retourne son bord inferieur.</summary>
    private static double DessinerTableau(PdfSimple pdf, SemaineApi semaine)
    {
        var haut = 100;

        // Bandeau d'en-tete, en gris clair pour rester lisible a l'impression.
        pdf.Rectangle(Marge, haut, PdfSimple.Largeur - 2 * Marge, HauteurEntete, 0.90);

        var titres = new[] { "Jour", "Date", "Arrivée", "Pause", "Départ", "Durée", "Observation" };

        var x = Marge;

        for (var colonne = 0; colonne < Colonnes.Length; colonne++)
        {
            pdf.Texte(
                x + Colonnes[colonne] / 2,
                haut + 6,
                titres[colonne],
                9,
                gras: true,
                alignement: 1);

            x += Colonnes[colonne];
        }

        var y = haut + HauteurEntete;

        for (var index = 0; index < 7; index++)
        {
            var jour = semaine.Jours.FirstOrDefault(j => j.Index == index);

            x = Marge;

            var valeurs = new[]
            {
                NomsJours[index],
                jour is null ? "—" : Court(jour.Date),
                jour?.Arrivee ?? "—",
                EnPause(jour),
                jour?.Depart ?? "—",
                jour?.Travaille ?? "—",
                Observation(jour)
            };

            for (var colonne = 0; colonne < Colonnes.Length; colonne++)
            {
                // Le jour et l'observation se lisent a gauche, les heures et la
                // duree sont centrees : c'est la disposition de la feuille.
                var alignement = colonne is 0 or 6 ? 0 : 1;
                var position = alignement == 0
                    ? x + 6
                    : x + Colonnes[colonne] / 2;

                pdf.Texte(position, y + 7, valeurs[colonne], 10, alignement: alignement);
                x += Colonnes[colonne];
            }

            y += HauteurLigne;
            pdf.Trait(Marge, y, PdfSimple.Largeur - 2 * Marge, 0.4, 0.75);
        }

        return y;
    }

    private static void DessinerTotaux(
        PdfSimple pdf,
        SemaineApi semaine,
        double haut,
        decimal? brut,
        decimal? net)
    {
        var y = haut + 24;

        var travaille = EnDuree(semaine.TotalTravaille);
        var solidarite = EnDuree(semaine.Solidarite);
        var paye = travaille - solidarite;

        pdf.Texte(Marge, y, "Totaux de la semaine", 12, gras: true);
        y += 22;

        var ligneTravaille = solidarite > TimeSpan.Zero
            ? $"Travaillé : {Durees.Formater(paye)}  +  ({Durees.Formater(solidarite)}) de solidarité"
            : $"Travaillé : {Durees.Formater(travaille)}";

        pdf.Texte(Marge, y, ligneTravaille, 11);
        y += 17;

        var supplementaires =
            $"Heures supplémentaires : {semaine.SupDix} à 10 %   ·   "
            + $"{semaine.SupVingtCinq} à 25 %   ·   {semaine.Dimanche} le dimanche";

        pdf.Texte(Marge, y, supplementaires, 11);
        y += 17;

        var contrat = TimeSpan.FromMinutes(semaine.ContratHebdomadaireMinutes);
        var manque = travaille < contrat ? contrat - travaille : TimeSpan.Zero;

        pdf.Texte(
            Marge,
            y,
            $"Manque : {(manque > TimeSpan.Zero ? Durees.Formater(manque) : "aucun")}",
            11);

        // Les montants, s'ils sont connus, sont mis en avant a droite : c'est
        // ce que l'on cherche d'abord sur une feuille imprimee.
        if (brut is > 0 || net is > 0)
        {
            var droite = PdfSimple.Largeur - Marge;

            pdf.Texte(droite, haut + 24, "Montants", 12, gras: true, alignement: 2);

            pdf.Texte(
                droite,
                haut + 46,
                $"Brut : {(brut is > 0 ? Montant(brut.Value) : "—")}",
                13,
                gras: true,
                alignement: 2);

            pdf.Texte(
                droite,
                haut + 66,
                $"Net : {(net is > 0 ? Montant(net.Value) : "—")}",
                13,
                gras: true,
                alignement: 2);
        }
    }

    private static void DessinerPied(PdfSimple pdf, string? version)
    {
        var mention = $"Édité le {DateTime.Now.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}";

        if (!string.IsNullOrWhiteSpace(version))
        {
            mention += $"  ·  MelTime {version}";
        }

        pdf.Trait(Marge, PdfSimple.Hauteur - 40, PdfSimple.Largeur - 2 * Marge, 0.4, 0.8);
        pdf.Texte(Marge, PdfSimple.Hauteur - 34, mention, 8, gris: 0.45);
    }

    /// <summary>Pause sous la forme « 12:00 - 13:00 », ou un tiret si absente.</summary>
    private static string EnPause(JourApi? jour)
    {
        if (jour is null || jour.PauseDebut is null || jour.PauseFin is null)
        {
            return "—";
        }

        return $"{jour.PauseDebut} - {jour.PauseFin}";
    }

    /// <summary>Motif de la journee, tel qu'il doit apparaitre sur le papier.</summary>
    private static string Observation(JourApi? jour)
    {
        if (jour is null)
        {
            return string.Empty;
        }

        if (jour.MaladieNonPayee)
        {
            return "Arrêt non payé";
        }

        if (jour.Maladie)
        {
            return "Arrêt maladie";
        }

        if (jour.Conge)
        {
            return "Congé payé";
        }

        if (jour.Solidarite)
        {
            return "Solidarité";
        }

        if (jour.Ferie)
        {
            return "Férié";
        }

        return string.Empty;
    }

    private static string EnDate(string date) =>
        DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var valeur)
            ? valeur.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
            : date;

    private static string Court(string date) =>
        DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var valeur)
            ? valeur.ToString("ddd dd/MM", CultureInfo.GetCultureInfo("fr-FR"))
            : date;

    private static string Montant(decimal valeur) =>
        valeur.ToString("N2", CultureInfo.GetCultureInfo("fr-FR")) + " €";

    /// <summary>Relit une duree transmise par l'API, au format « hh:mm ».</summary>
    private static TimeSpan EnDuree(string? texte)
    {
        if (string.IsNullOrWhiteSpace(texte))
        {
            return TimeSpan.Zero;
        }

        var negatif = texte.StartsWith("-", StringComparison.Ordinal);

        if (negatif)
        {
            texte = texte[1..];
        }

        var morceaux = texte.Split(':');

        if (morceaux.Length != 2
            || !int.TryParse(morceaux[0], NumberStyles.None, CultureInfo.InvariantCulture, out var heures)
            || !int.TryParse(morceaux[1], NumberStyles.None, CultureInfo.InvariantCulture, out var minutes))
        {
            return TimeSpan.Zero;
        }

        var duree = TimeSpan.FromMinutes(heures * 60 + minutes);
        return negatif ? duree.Negate() : duree;
    }
}
