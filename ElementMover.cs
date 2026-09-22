using System;
using ArcGIS.Desktop.Layouts;

namespace StackAlignAddIn
{
  /// <summary>Pomicanje elemenata, s posebnim tretmanom grupa.</summary>
  internal static class ElementMover
  {
    /// <summary>Tolerancija za usporedbu koordinata (page units).</summary>
    private const double Tol = 1e-6;

    /// <summary>
    /// Pomakne element za (dx, dy).
    ///
    /// Namjerno koristimo SetX(GetX() + dx) umjesto apsolutnog postavljanja:
    /// delta je neovisna o tome gdje je elementov anchor, pa anchor uopce
    /// ne moramo dirati ni vracati natrag.
    ///
    /// GroupElement: specifikacija tvrdi da djeca ne prate roditelja. Umjesto
    /// da to pretpostavimo, MJERIMO - zabiljezimo poziciju jednog djeteta prije
    /// pomaka i provjerimo je li se pomaknulo samo. Djecu diramo samo ako nije.
    /// Tako je kod ispravan bez obzira ponasa li se SDK ovako ili onako.
    /// </summary>
    public static void MoveBy(Element element, double dx, double dy)
    {
      if (Math.Abs(dx) < Tol && Math.Abs(dy) < Tol) return;

      // Sonda: prvo dijete grupe, ako grupa uopce ima djecu.
      Element probe = null;
      double probeX = 0, probeY = 0;
      var group = element as GroupElement;
      if (group != null && group.Elements.Count > 0)
      {
        probe = group.Elements[0];
        probeX = probe.GetX();
        probeY = probe.GetY();
      }

      element.SetX(element.GetX() + dx);
      element.SetY(element.GetY() + dy);

      if (probe == null) return;   // nije grupa (ili je prazna) - gotovi smo

      bool childFollowed =
        Math.Abs(probe.GetX() - (probeX + dx)) < Tol &&
        Math.Abs(probe.GetY() - (probeY + dy)) < Tol;

      if (childFollowed) return;   // SDK je sam pomaknuo djecu

      // SDK nije pomaknuo djecu -> pomicemo ih sami.
      // Rekurzija pokriva ugnijezdene grupe.
      foreach (var child in group.Elements)
        MoveBy(child, dx, dy);
    }
  }
}
