using System.Linq;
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

  /// <summary>Postavke koje korisnik mijenja u ribbonu.</summary>
  internal static class StackSettings
  {
    /// <summary>Razmak izmedu slozenih elemenata, u milimetrima. Default 0.</summary>
    public static double GapMm { get; set; } = 0.0;

    /// <summary>Broj stupaca za slaganje u resetku. Default 2.</summary>
    public static int Columns { get; set; } = 2;

    /// <summary>
    /// Zadnji upotrijebljeni nacin slaganja, ili null ako korisnik jos nije slagao.
    /// Spinneri na temelju toga znaju mogu li uzivo ponoviti slaganje.
    /// </summary>
    public static StackMode? LastMode { get; set; } = null;
  }
}
