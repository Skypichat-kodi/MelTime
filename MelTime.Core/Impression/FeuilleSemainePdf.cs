using System.Globalization;
using MelTime.Core.Agenda;
using MelTime.Core.Api;

namespace MelTime.Core.Impression;

/// <summary>
/// Feuille de temps d'une semaine, prete a imprimer.
///
/// Une page A4 paysage : un bandeau bleu rappelle qui, quelle semaine et quel
/// contrat ; le tableau porte les sept journees, avec des couleurs qui
/// distinguent d'un coup d'oeil le travail des absences ; le bas rassemble les
/// totaux et, si les tarifs sont renseignes, les montants brut et net.
///
/// Aucune signature : le document sert a verifier et a archiver, pas a etre
/// signe. Les montants sont facultatifs : sans tarifs saisis, le PDF reste
/// utilisable.
/// </summary>
public static class FeuilleSemainePdf
{
    private const double Marge = 40;
    private const double HauteurBandeau = 70;
    private const double HauteurEntete = 24;
    private const double HauteurLigne = 32;

    private static readonly string[] NomsJours =
    {
        "Lundi", "Mardi", "Mercredi", "Jeudi", "Vendredi", "Samedi", "Dimanche"
    };

    /// <summary>Largeur des sept colonnes du tableau, en points.</summary>
    private static readonly double[] Colonnes = { 95, 105, 85, 145, 85, 95, 152 };

    /// <summary>
    /// Compose le document. Les montants peuvent etre nuls : l'encadre
    /// correspondant est alors omis.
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

        DessinerBandeau(pdf, semaine, nomClient);
        var bas = DessinerTableau(pdf, semaine);
        DessinerTotaux(pdf, semaine, bas, brut, net);
        DessinerPied(pdf, version);

        return pdf.Rendre();
    }

    private static void DessinerBandeau(PdfSimple pdf, SemaineApi semaine, string nomClient)
    {
        pdf.Rectangle(0, 0, PdfSimple.Largeur, HauteurBandeau, Couleur.BleuNuit);

        // Filet d'accent, comme un liseré sous le bandeau.
        pdf.Rectangle(0, HauteurBandeau, PdfSimple.Largeur, 3, Couleur.BleuAccent);

        pdf.Texte(Marge, 16, "Feuille de temps", 19, gras: true, couleur: Couleur.BleuClair);

        if (!string.IsNullOrWhiteSpace(nomClient))
        {
            pdf.Texte(
                PdfSimple.Largeur - Marge,
                22,
                nomClient,
                13,
                gras: true,
                alignement: 2,
                couleur: Couleur.BleuClair);
        }

        var du = semaine.Jours.FirstOrDefault()?.Date ?? semaine.Lundi;
        var au = semaine.Jours.LastOrDefault()?.Date ?? semaine.Lundi;

        var sousTitre = $"Semaine {semaine.Numero}  ·  du {EnDate(du)} au {EnDate(au)}";

        pdf.Texte(Marge, 44, sousTitre, 10, couleur: new Couleur(168, 200, 224));

        var contrat = TimeSpan.FromMinutes(semaine.ContratHebdomadaireMinutes);

        pdf.Texte(
            PdfSimple.Largeur - Marge,
            44,
            $"Contrat {Durees.Formater(contrat)}",
            10,
            alignement: 2,
            couleur: new Couleur(168, 200, 224));
    }

    /// <summary>Dessine le tableau des jours et retourne son bord inferieur.</summary>
    private static double DessinerTableau(PdfSimple pdf, SemaineApi semaine)
    {
        var haut = 104;
        var largeurTable = PdfSimple.Largeur - 2 * Marge;

        pdf.Rectangle(Marge, haut, largeurTable, HauteurEntete, Couleur.BleuClair);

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
                alignement: 1,
                couleur: Couleur.BleuNuit);

            x += Colonnes[colonne];
        }

        var y = haut + HauteurEntete;

        for (var index = 0; index < 7; index++)
        {
            var jour = semaine.Jours.FirstOrDefault(j => j.Index == index);

            // Lignes alternees : l'oeil suit la ligne sans la perdre.
            if (index % 2 == 1)
            {
                pdf.Rectangle(Marge, y, largeurTable, HauteurLigne, Couleur.LigneAlternee);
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
                var position = alignement == 0 ? x + 7 : x + Colonnes[colonne] / 2;

                pdf.Texte(
                    position,
                    y + 10,
                    valeurs[colonne],
                    10.5,
                    gras: colonne == 5,
                    alignement: alignement,
                    couleur: CouleurDe(colonne, jour));

                x += Colonnes[colonne];
            }

            y += HauteurLigne;
            pdf.Trait(Marge, y, largeurTable, 0.4, Couleur.Filet);
        }

        // Filets verticaux : ils delimitent les colonnes sans les alourdir.
        x = Marge;

        for (var colonne = 0; colonne < Colonnes.Length - 1; colonne++)
        {
            x += Colonnes[colonne];
            pdf.TraitVertical(x, haut, y - haut, 0.3, Couleur.Filet);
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
        var y = haut + 30;
        var hauteur = 112;
        var largeurGauche = 430;
        var largeurDroite = PdfSimple.Largeur - 2 * Marge - largeurGauche - 16;
        var xDroite = Marge + largeurGauche + 16;

        pdf.Rectangle(Marge, y, largeurGauche, hauteur, Couleur.FondTotaux);
        pdf.Cadre(Marge, y, largeurGauche, hauteur, 0.6, Couleur.Filet);

        pdf.Texte(Marge + 12, y + 10, "Totaux de la semaine", 11, gras: true, couleur: Couleur.BleuNuit);

        var travaille = EnDuree(semaine.TotalTravaille);
        var solidarite = EnDuree(semaine.Solidarite);
        var paye = travaille - solidarite;

        var ligne = y + 36;

        // Travaillé, avec la part de solidarite : deux valeurs, deux couleurs.
        pdf.Texte(Marge + 12, ligne, "Travaillé", 10, couleur: Couleur.TexteSecondaire);
        pdf.Texte(Marge + 96, ligne, Durees.Formater(paye), 11, gras: true, couleur: Couleur.BleuAccent);

        if (solidarite > TimeSpan.Zero)
        {
            pdf.Texte(
                Marge + 156,
                ligne,
                $"+ ({Durees.Formater(solidarite)}) solidarité",
                9,
                couleur: Couleur.Ambre);
        }

        ligne += 24;

        pdf.Texte(Marge + 12, ligne, "Majorations", 10, couleur: Couleur.TexteSecondaire);
        pdf.Texte(Marge + 96, ligne, semaine.SupDix, 10, gras: true, couleur: Couleur.BleuAccent);
        pdf.Texte(Marge + 142, ligne, "à 10 %", 9, couleur: Couleur.TexteSecondaire);
        pdf.Texte(Marge + 196, ligne, semaine.SupVingtCinq, 10, gras: true, couleur: Couleur.BleuNuit);
        pdf.Texte(Marge + 242, ligne, "à 25 %", 9, couleur: Couleur.TexteSecondaire);
        pdf.Texte(Marge + 300, ligne, semaine.Dimanche, 10, gras: true, couleur: Couleur.Violet);
        pdf.Texte(Marge + 346, ligne, "dimanche", 9, couleur: Couleur.TexteSecondaire);

        ligne += 24;

        var contrat = TimeSpan.FromMinutes(semaine.ContratHebdomadaireMinutes);
        var manque = travaille < contrat ? contrat - travaille : TimeSpan.Zero;

        pdf.Texte(Marge + 12, ligne, "Manque", 10, couleur: Couleur.TexteSecondaire);
        pdf.Texte(
            Marge + 96,
            ligne,
            manque > TimeSpan.Zero ? Durees.Formater(manque) : "aucun",
            11,
            gras: manque > TimeSpan.Zero,
            couleur: manque > TimeSpan.Zero ? Couleur.Rouge : Couleur.TexteSecondaire);

        // Montants : un fond plein, comme un cachet. Ils sautent aux yeux.
        if (brut is > 0 || net is > 0)
        {
            pdf.Rectangle(xDroite, y, largeurDroite, hauteur, Couleur.BleuNuit);

            pdf.Texte(xDroite + 14, y + 10, "Montants", 11, gras: true, couleur: Couleur.BleuClair);

            pdf.Texte(xDroite + 14, y + 36, "Brut", 9, couleur: new Couleur(168, 200, 224));
            pdf.Texte(
                xDroite + 14,
                y + 48,
                brut is > 0 ? Montant(brut.Value) : "—",
                16,
                gras: true,
                couleur: Couleur.BleuClair);

            pdf.Texte(xDroite + 14, y + 78, "Net", 9, couleur: new Couleur(168, 200, 224));
            pdf.Texte(
                xDroite + 14,
                y + 90,
                net is > 0 ? Montant(net.Value) : "—",
                16,
                gras: true,
                couleur: Couleur.BleuClair);
        }
        else
        {
            pdf.Cadre(xDroite, y, largeurDroite, hauteur, 0.6, Couleur.Filet);
            pdf.Texte(
                xDroite + largeurDroite / 2,
                y + 42,
                "Tarifs non renseignés",
                9,
                alignement: 1,
                couleur: Couleur.TexteSecondaire);
        }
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
