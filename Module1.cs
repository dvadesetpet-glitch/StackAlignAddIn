using ArcGIS.Desktop.Framework;
using ArcGIS.Desktop.Framework.Contracts;

namespace StackAlignAddIn
{
  /// <summary>
  /// Glavni modul add-ina. Pro ga instancira lijeno (autoLoad="false"),
  /// tek kad korisnik prvi put klikne neko dugme iz ovog modula.
  /// </summary>
  internal class Module1 : Module
  {
    private static Module1 _this = null;

    /// <summary>Singleton pristup modulu.</summary>
    public static Module1 Current =>
      _this ??= (Module1)FrameworkApplication.FindModule("StackAlign_Module");

    /// <summary>Dopusti Pro-u da istovari modul (nemamo neoslobodenih resursa).</summary>
    protected override bool CanUnload() => true;
  }
}
