using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using ArcGIS.Core.CIM;
using ArcGIS.Core.Geometry;
using ArcGIS.Desktop.Layouts;

namespace StackAlignAddIn
{
  /// <summary>Pomocne funkcije: konverzija jedinica i zajednicke poruke.</summary>
  internal static class LayoutHelpers
  {
    public const string DialogTitle = "Stack Tools";

    public const string MsgNoLayout   = "Otvori layout prvo.";
    public const string MsgTooFewSel  = "Odaberi barem 2 elementa.";

    /// <summary>
    /// Pretvara milimetre u page units aktivnog layouta.
    /// Layout moze biti u mm, inchima ili pointima; korisnik uvijek unosi mm.
    /// </summary>
    public static double MmToPageUnits(double mm, CIMPage page)
    {
      if (page?.Units == null) return mm;               // nepoznata jedinica -> bez konverzije
      return LinearUnit.Millimeters.ConvertTo(mm, page.Units);
    }

    /// <summary>
    /// Nadi element po imenu. Prvo FindElement, a ako on ne nade nista,
    /// pretrazi i elemente unutar grupa (GetElementsAsFlattenedList).
    /// Zvati na MCT-u.
    /// </summary>
    public static Element FindElementByName(Layout layout, string name)
    {
      return layout.FindElement(name)
          ?? layout.GetElementsAsFlattenedList().FirstOrDefault(e => e.Name == name);
    }

    /// <summary>Obrnuto od MmToPageUnits: page units aktivnog layouta u milimetre.</summary>
    public static double PageUnitsToMm(double value, CIMPage page)
    {
      if (page?.Units == null) return value;
      return page.Units.ConvertTo(value, LinearUnit.Millimeters);
    }
  }

  /// <summary>
  /// Postavke koje korisnik mijenja u ribbonu.
  /// Razmak i broj stupaca pamte se izmedu sesija, u malenoj JSON datoteci
  /// pod %AppData%\StackAlignAddIn\. Namjerno NE pamtimo LastMode: nakon
  /// pokretanja Pro-a prvi okret spinnera ne smije sam pomaknuti elemente.
  /// </summary>
  internal static class StackSettings
  {
    private static double _gapMm = 0.0;
    private static int _columns = 2;

    /// <summary>Razmak izmedu slozenih elemenata, u milimetrima. Default 0.</summary>
    public static double GapMm
    {
      get => _gapMm;
      set { _gapMm = value; Save(); }
    }

    /// <summary>Broj stupaca za slaganje u resetku. Default 2.</summary>
    public static int Columns
    {
      get => _columns;
      set { _columns = value; Save(); }
    }

    /// <summary>
    /// Zadnji upotrijebljeni nacin slaganja, ili null ako korisnik jos nije slagao.
    /// Spinneri na temelju toga znaju mogu li uzivo ponoviti slaganje.
    /// </summary>
    public static StackMode? LastMode { get; set; } = null;

    /// <summary>Prenosi li "Na sve layoute" i velicinu. Namjerno se ne pamti.</summary>
    public static bool IncludeSize { get; set; } = false;

    // --- trajno spremanje ---

    private static readonly string FilePath = Path.Combine(
      Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
      "StackAlignAddIn", "settings.json");

    private static bool _loaded;

    private sealed class Stored { public double GapMm { get; set; } public int Columns { get; set; } }

    /// <summary>Ucitaj spremljene vrijednosti. Zove se iz konstruktora spinnera.</summary>
    public static void Load()
    {
      if (_loaded) return;
      _loaded = true;                                  // i na gresci - ne pokusavamo opet
      try
      {
        if (!File.Exists(FilePath)) return;
        var s = JsonSerializer.Deserialize<Stored>(File.ReadAllText(FilePath));
        if (s == null) return;
        // Clamp na iste granice koje ima spinner u Config.daml.
        _gapMm   = Math.Clamp(s.GapMm, 0, 500);
        _columns = Math.Clamp(s.Columns, 1, 20);
      }
      catch
      {
        // Ostaju defaulti. Postavke nisu vrijedne poruke korisniku.
      }
    }

    private static void Save()
    {
      if (!_loaded) return;                            // ne prepisuj datoteku prije ucitavanja
      try
      {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
        File.WriteAllText(FilePath, JsonSerializer.Serialize(new Stored { GapMm = _gapMm, Columns = _columns }));
      }
      catch
      {
        // Nema veze ako ne uspije - postavke su udobnost, ne podatak.
      }
    }
  }
}
