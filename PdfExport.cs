using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using ArcGIS.Desktop.Core;
using ArcGIS.Desktop.Framework.Threading.Tasks;
using ArcGIS.Desktop.Layouts;
using ArcGIS.Desktop.Mapping;
using Button = ArcGIS.Desktop.Framework.Contracts.Button;
using MessageBox = ArcGIS.Desktop.Framework.Dialogs.MessageBox;

namespace StackAlignAddIn
{
  /// <summary>
  /// Izveze SVE layoute projekta u zasebne PDF-ove, imenovane po layoutu.
  ///
  /// Layout koji ima ukljucen map series izvozi se sa SVIM stranicama u
  /// jedan PDF; inace bi Export dao samo trenutnu stranicu.
  /// </summary>
  internal class ExportAllPdfButton : Button
  {
    /// <summary>Rezolucija izvoza (dpi). Standard za tisak.</summary>
    private const int Dpi = 300;

    private sealed class Job
    {
      public Layout Layout;
      public string FilePath;
      public int SeriesPages;        // 0 = nema map seriesa
    }

    protected override async void OnClick()
    {
      try
      {
        if (Project.Current == null) return;

        // 1. Mapa (OpenFolderDialog je u WPF-u od .NET 8).
        var picker = new Microsoft.Win32.OpenFolderDialog
        {
          Title = "Mapa za PDF-ove",
          InitialDirectory = Project.Current.HomeFolderPath ?? string.Empty,
        };
        if (picker.ShowDialog() != true) return;
        string folder = picker.FolderName;

        // 2. Popis poslova (nista se jos ne izvozi).
        var jobs = await QueuedTask.Run(() =>
        {
          var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
          var list = new List<Job>();

          foreach (var item in Project.Current.GetItems<LayoutProjectItem>())
          {
            var layout = item.GetLayout();
            if (layout == null) continue;

            var series = layout.MapSeries;
            list.Add(new Job
            {
              Layout      = layout,
              FilePath    = Path.Combine(folder, UniqueFileName(layout.Name, used) + ".pdf"),
              SeriesPages = series != null && series.Enabled ? series.PageCount : 0,
            });
          }
          return list;
        });

        if (jobs.Count == 0)
        {
          MessageBox.Show("Projekt nema nijedan layout.", LayoutHelpers.DialogTitle);
          return;
        }

        // 3. Potvrda; posebno upozori na postojece datoteke.
        var existing = jobs.Where(j => File.Exists(j.FilePath)).ToList();
        var sb = new StringBuilder();
        sb.AppendLine($"Izvoz {jobs.Count} layout(a) u:");
        sb.AppendLine($"  {folder}");
        sb.AppendLine();
        foreach (var j in jobs)
          sb.AppendLine($"  {Path.GetFileName(j.FilePath)}"
                      + (j.SeriesPages > 0 ? $"   (map series, {j.SeriesPages} stranica u jednom PDF-u)" : ""));
        if (existing.Count > 0)
        {
          sb.AppendLine();
          sb.AppendLine($"PAZNJA: {existing.Count} datoteka vec postoji i bit ce prepisana:");
          foreach (var j in existing) sb.AppendLine($"  {Path.GetFileName(j.FilePath)}");
        }
        sb.AppendLine();
        sb.AppendLine("Nastaviti?");

        if (MessageBox.Show(sb.ToString(), LayoutHelpers.DialogTitle,
                            MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
          return;

        // 4. Izvoz: jedan QueuedTask po layoutu, da se napredak vidi izmedu njih.
        var progress = new ProgressDialog("Izvoz PDF-ova", "Odustani", (uint)jobs.Count, false);
        var status = new CancelableProgressorSource(progress);
        int done = 0;
        var failed = new List<string>();

        progress.Show();
        try
        {
          foreach (var job in jobs)
          {
            if (status.CancellationTokenSource.IsCancellationRequested) break;

            status.Progressor.Message = $"{Path.GetFileName(job.FilePath)}  ({done + 1}/{jobs.Count})";

            string error = await QueuedTask.Run(() =>
            {
              try
              {
                var pdf = new PDFFormat
                {
                  OutputFileName = job.FilePath,
                  Resolution     = Dpi,
                  DoEmbedFonts   = true,
                };

                if (job.SeriesPages > 0)
                  job.Layout.Export(pdf, new MapSeriesExportOptions
                  {
                    ExportPages       = ExportPages.All,
                    ExportFileOptions = ExportFileOptions.ExportAsSinglePDF,
                  });
                else
                  job.Layout.Export(pdf);

                return null;
              }
              catch (Exception ex)
              {
                // Npr. PDF otvoren u citacu pa je datoteka zakljucana.
                return ex.Message;
              }
            });

            if (error == null) done++;
            else failed.Add($"  {job.Layout.Name}: {error}");

            status.Progressor.Value = (uint)(done + failed.Count);
          }
        }
        finally
        {
          progress.Hide();
        }

        // 5. Sazetak.
        string summary = $"Izvezeno {done} od {jobs.Count} layout(a) u:\n  {folder}";
        if (failed.Count > 0)
          summary += $"\n\nNije uspjelo ({failed.Count}):\n" + string.Join("\n", failed);
        MessageBox.Show(summary, LayoutHelpers.DialogTitle);
      }
      catch (Exception ex)
      {
        MessageBox.Show(ex.ToString(), LayoutHelpers.DialogTitle + " - greska");
      }
    }

    /// <summary>
    /// Ime layouta -> valjano ime datoteke. Zabranjene znakove zamijeni
    /// podvlakom, a ako dva layouta tako dobiju isto ime, dodaj brojku.
    /// </summary>
    private static string UniqueFileName(string layoutName, HashSet<string> used)
    {
      var sb = new StringBuilder(layoutName.Length);
      var invalid = Path.GetInvalidFileNameChars();
      foreach (char c in layoutName)
        sb.Append(Array.IndexOf(invalid, c) >= 0 ? '_' : c);

      string baseName = sb.ToString().Trim();
      if (baseName.Length == 0) baseName = "Layout";

      string name = baseName;
      for (int i = 2; !used.Add(name); i++)
        name = $"{baseName} ({i})";
      return name;
    }
  }
}
