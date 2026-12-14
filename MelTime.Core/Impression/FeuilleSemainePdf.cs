using System.Globalization;
using MelTime.Core.Agenda;
using MelTime.Core.Api;

namespace MelTime.Core.Impression;

/// <summary>
/// Feuille de temps d'une semaine, prete a imprimer.
///
/// Une page A4 paysage. Le numero de semaine occupe la place principale : sur
/// une feuille imprimee, c'est ce qu'on cherche en premier. Le tableau porte
/// les sept journees, chaque colonne ayant sa teinte et chaque cellule son
/// cadre ; le bas rassemble les totaux.
///
/// Aucun montant : la feuille sert a attester du temps accompli, pas a servir
/// de bulletin de paie.
/// </summary>
public static class FeuilleSemainePdf
{
    private const double Marge = 40;
    private const double HauteurBandeau = 92;
    private const double HauteurEntete = 26;
    private const double HauteurLigne = 36;

    private static readonly string[] NomsJours =
    {
        "Lundi", "Mardi", "Mercredi", "Jeudi", "Vendredi", "Samedi", "Dimanche"
    };

    /// <summary>Largeur des sept colonnes du tableau, en points.</summary>
    private static readonly double[] Colonnes = { 95, 105, 85, 145, 85, 95, 152 };

    /// <summary>Fond de l'en-tete, une teinte par colonne.</summary>
    private static readonly Couleur[] TeintesEntete =
    {
        new(11, 79, 122),     // Jour
        new(14, 90, 138),     // Date
        new(18, 105, 154),    // Arrivée
        new(22, 120, 170),    // Pause
        new(26, 135, 186),    // Départ
        new(0, 120, 212),     // Durée
        new(91, 58, 142)      // Observation
    };

    /// <summary>Fond des cellules, une teinte par colonne.</summary>
    private static readonly Couleur[] TeintesCellule =
    {
        new(238, 244, 250),   // Jour
        new(243, 248, 252),   // Date
        new(250, 252, 254),   // Arrivée
        new(250, 252, 254),   // Pause
        new(250, 252, 254),   // Départ
        new(232, 241, 251),   // Durée
        new(253, 247, 238)    // Observation
    };

    /// <summary>
    /// Compose le document.
    /// </summary>
    public static byte[] Generer(SemaineApi semaine, string nomClient, string? version = null)
    {
        ArgumentNullException.ThrowIfNull(semaine);

        var pdf = new PdfSimple();

        DessinerBandeau(pdf, semaine, nomClient);
        var bas = DessinerTableau(pdf, semaine);
        DessinerTotaux(pdf, semaine, bas);
        DessinerPied(pdf, version);

        return pdf.Rendre();
    }

    private static void DessinerBandeau(PdfSimple pdf, SemaineApi semaine, string nomClient)
    {
        pdf.Rectangle(0, 0, PdfSimple.Largeur, HauteurBandeau, Couleur.BleuNuit);
        pdf.Rectangle(0, HauteurBandeau, PdfSimple.Largeur, 3, Couleur.BleuAccent);

        // Le numero de semaine, en grand : c'est ce qu'on cherche d'abord.
        pdf.Texte(Marge, 22, $"S{semaine.Numero}", 44, gras: true, couleur: Couleur.BleuClair);

        var du = semaine.Jours.FirstOrDefault()?.Date ?? semaine.Lundi;
        var au = semaine.Jours.LastOrDefault()?.Date ?? semaine.Lundi;

        pdf.Texte(Marge + 118, 34, $"du {EnDate(du)}", 14, couleur: Couleur.BleuClair);
        pdf.Texte(Marge + 118, 56, $"au {EnDate(au)}", 14, couleur: Couleur.BleuClair);

        if (!string.IsNullOrWhiteSpace(nomClient))
        {
            pdf.Texte(
                PdfSimple.Largeur - Marge,
                32,
                nomClient,
                14,
                gras: true,
                alignement: 2,
                couleur: Couleur.BleuClair);
        }

        var contrat = TimeSpan.FromMinutes(semaine.ContratHebdomadaireMinutes);

        pdf.Texte(
            PdfSimple.Largeur - Marge,
            56,
            $"Contrat {Durees.Formater(contrat)}",
            11,
            alignement: 2,
            couleur: new Couleur(168, 200, 224));
    }

    /// <summary>Dessine le tableau des jours et retourne son bord inferieur.</summary>
    private static double DessinerTableau(PdfSimple pdf, SemaineApi semaine)
    {
        var haut = 116;
        var largeurTable = PdfSimple.Largeur - 2 * Marge;

        var titres = new[] { "Jour", "Date", "Arrivée", "Pause", "Départ", "Durée", "Observation" };

        // En-tete : une teinte par colonne, texte blanc.
        var x = Marge;

        for (var colonne = 0; colonne < Colonnes.Length; colonne++)
        {
            pdf.Rectangle(x, haut, Colonnes[colonne], HauteurEntete, TeintesEntete[colonne]);

            pdf.Texte(
                x + Colonnes[colonne] / 2,
                haut + 9,
                titres[colonne],
                9.5,
                gras: true,
                alignement: 1,
                couleur: Couleur.BleuClair);

            x += Colonnes[colonne];
        }

        var y = haut + HauteurEntete;

        for (var index = 0; index < 7; index++)
        {
            var jour = semaine.Jours.FirstOrDefault(j => j.Index == index);

            // Fond de chaque cellule, selon sa colonne.
            x = Marge;

            for (var colonne = 0; colonne < Colonnes.Length; colonne++)
            {
                pdf.Rectangle(x, y, Colonnes[colonne], HauteurLigne, TeintesCellule[colonne]);
                x += Colonnes[colonne];
            }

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
                var alignement = colonne is 0 or 6 ? 0 : 1;
                var position = alignement == 0 ? x + 8 : x + Colonnes[colonne] / 2;

                pdf.Texte(
                    position,
                    y + 12,
                    valeurs[colonne],
                    10.5,
                    gras: colonne == 5,
                    alignement: alignement,
                    couleur: CouleurDe(colonne, jour));

                x += Colonnes[colonne];
            }

            y += HauteurLigne;
        }

        // Cadre des cellules : horizontales puis verticales, en une seule teinte.
        for (var ligne = 0; ligne <= 7; ligne++)
        {
            pdf.Trait(Marge, haut + HauteurEntete + ligne * HauteurLigne, largeurTable, 0.5, Couleur.Filet);
        }

        x = Marge;

        for (var colonne = 0; colonne <= Colonnes.Length; colonne++)
        {
            pdf.TraitVertical(x, haut, y - haut, 0.5, Couleur.Filet);

            if (colonne < Colonnes.Length)
            {
                x += Colonnes[colonne];
            }
        }

        return y;
    }

    private static void DessinerTotaux(PdfSimple pdf, SemaineApi semaine, double haut)
    {
        var y = haut + 28;
        var largeur = PdfSimple.Largeur - 2 * Marge;

        pdf.Rectangle(Marge, y, largeur, 84, Couleur.FondTotaux);
        pdf.Cadre(Marge, y, largeur, 84, 0.6, Couleur.Filet);

        var travaille = EnDuree(semaine.TotalTravaille);
        var solidarite = EnDuree(semaine.Solidarite);
        var paye = travaille - solidarite;

        // Bloc 1 : le temps travaille.
        pdf.Texte(Marge + 14, y + 12, "Travaillé", 10, couleur: Couleur.TexteSecondaire);
        pdf.Texte(Marge + 14, y + 28, Durees.Formater(paye), 20, gras: true, couleur: Couleur.BleuAccent);

        if (solidarite > TimeSpan.Zero)
        {
            pdf.Texte(
                Marge + 110,
                y + 34,
                $"+ ({Durees.Formater(solidarite)}) solidarité",
                9,
                couleur: Couleur.Ambre);
        }

        // Bloc 2 : les majorations, en une ligne.
        pdf.Texte(Marge + 262, y + 12, "Majorations", 10, couleur: Couleur.TexteSecondaire);

        pdf.Texte(Marge + 262, y + 28, semaine.SupDix, 13, gras: true, couleur: Couleur.BleuAccent);
        pdf.Texte(Marge + 306, y + 31, "à 10 %", 9, couleur: Couleur.TexteSecondaire);

        pdf.Texte(Marge + 360, y + 28, semaine.SupVingtCinq, 13, gras: true, couleur: Couleur.BleuNuit);
        pdf.Texte(Marge + 404, y + 31, "à 25 %", 9, couleur: Couleur.TexteSecondaire);

        pdf.Texte(Marge + 458, y + 28, semaine.Dimanche, 13, gras: true, couleur: Couleur.Violet);
        pdf.Texte(Marge + 502, y + 31, "dimanche", 9, couleur: Couleur.TexteSecondaire);

        // Bloc 3 : le manque au contrat.
        var contrat = TimeSpan.FromMinutes(semaine.ContratHebdomadaireMinutes);
        var manque = travaille < contrat ? contrat - travaille : TimeSpan.Zero;

        pdf.Texte(Marge + 620, y + 12, "Manque", 10, couleur: Couleur.TexteSecondaire);
        pdf.Texte(
            Marge + 620,
            y + 28,
            manque > TimeSpan.Zero ? Durees.Formater(manque) : "aucun",
            manque > TimeSpan.Zero ? 20 : 13,
            gras: manque > TimeSpan.Zero,
            couleur: manque > TimeSpan.Zero ? Couleur.Rouge : Couleur.TexteSecondaire);
    }

    private static void DessinerPied(PdfSimple pdf, string? version)
    {
        var mention = $"Édité le {DateTime.Now.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}";

        if (!string.IsNullOrWhiteSpace(version))
        {
            mention += $"  ·  MelTime {version}";
        }

        pdf.Trait(Marge, PdfSimple.Hauteur - 40, PdfSimple.Largeur - 2 * Marge, 0.4, Couleur.Filet);
        pdf.Texte(Marge, PdfSimple.Hauteur - 32, mention, 8, couleur: Couleur.TexteSecondaire);
    }

    /// <summary>Couleur d'une cellule, selon la colonne et l'etat de la journee.</summary>
    private static Couleur CouleurDe(int colonne, JourApi? jour)
    {
        var observation = Observation(jour);

        return colonne switch
        {
            // La duree porte la couleur de l'observation, comme dans le client.
            5 => observation switch
            {
                "Arrêt non payé" or "Arrêt maladie" => Couleur.Rouge,
                "Congé payé" => Couleur.BleuAccent,
                "Solidarité" => Couleur.Ambre,
                "Férié" => Couleur.Violet,
                _ => Couleur.BleuAccent
            },

            6 => observation switch
            {
                "Arrêt non payé" or "Arrêt maladie" => Couleur.Rouge,
                "Congé payé" => Couleur.BleuAccent,
                "Solidarité" => Couleur.Ambre,
                "Férié" => Couleur.Violet,
                _ => Couleur.TexteSecondaire
            },

            // Les horaires absents restent discrets.
            >= 2 and <= 4 => jour?.Arrivee is null ? Couleur.Gris : Couleur.Texte,

            _ => Couleur.Texte
        };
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
