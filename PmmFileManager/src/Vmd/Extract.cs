using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using MmdAssetMethods.Converter;
using MmdAssetMethods.Pmm;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace PmmFileManager;

public partial class MainWindow
{
    private PolygonMovieMaker? _vmdProject;
    private string _vmdPmmPath = "";
    private string _vmdOutputDirectory = "";

    private void InitializeVmdExtractor()
    {
        VmdModelList.ItemsSource = VmdModels;
        ResetVmdRows();
        UpdateVmdExtractorState();
    }

    private void ResetVmdRows()
    {
        VmdModels.Clear();
        for (var index = 0; index < PlaceholderRowCount; index++) VmdModels.Add(new VmdModelRow { SourceIndex = -1 });
    }

    private Task SyncVmdProjectAsync(PolygonMovieMaker project, string path)
    {
        _vmdProject = project;
        _vmdPmmPath = Path.GetFullPath(path);
        VmdModels.Clear();

        foreach (var projectRow in Models)
        {
            if (projectRow.SourceIndex < 0 || projectRow.SourceIndex >= project.Models.Count) continue;
            var model = project.Models[projectRow.SourceIndex];
            VmdModels.Add(new VmdModelRow
            {
                Key = projectRow.Key,
                Name = model.Name ?? "",
                SourceIndex = projectRow.SourceIndex,
                BoneKeys = model.Bones.Sum(bone => bone.Frames.Count),
                MorphKeys = model.Morphs.Sum(morph => morph.Frames.Count)
            });
        }
        if (VmdModels.Count == 0) ResetVmdRows();

        if (string.IsNullOrWhiteSpace(_vmdOutputDirectory) || !Directory.Exists(_vmdOutputDirectory))
        {
            _vmdOutputDirectory = Path.GetDirectoryName(_vmdPmmPath) ?? "";
            VmdOutputPathBox.Text = _vmdOutputDirectory;
        }

        AddLog($"VMD extraction target synced: {Path.GetFileName(_vmdPmmPath)} / Model {VmdModels.Count}");
        UpdateVmdExtractorState();
        return Task.CompletedTask;
    }

    private void ClearVmdProject()
    {
        _vmdProject = null;
        _vmdPmmPath = "";
        ResetVmdRows();
        UpdateVmdExtractorState();
    }
    private async void SelectVmdOutput(object? sender, RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = Tr("VMD保存先を選択", "Select VMD output folder", "选择VMD保存位置"),
            AllowMultiple = false
        });
        var path = folders.FirstOrDefault()?.TryGetLocalPath();
        if (path == null) return;
        _vmdOutputDirectory = path;
        VmdOutputPathBox.Text = path;
        SaveSettings();
        UpdateVmdExtractorState();
    }

    private void VmdSelectionChanged(object? sender, SelectionChangedEventArgs e) => UpdateVmdExtractorState();

    private void VmdOptionChanged(object? sender, RoutedEventArgs e) => UpdateVmdExtractorState();

    private void UpdateVmdExtractorState()
    {
        if (VmdExtractButton == null || VmdModelList == null) return;
        var hasSelectedModel = VmdModelList.SelectedItems?.OfType<VmdModelRow>().Any(x => x.SourceIndex >= 0) == true;
        VmdMotion.IsEnabled = hasSelectedModel;
        VmdMorph.IsEnabled = hasSelectedModel;
        var extractsModel = hasSelectedModel && (VmdMotion.IsChecked == true || VmdMorph.IsChecked == true);
        var extractsCamera = VmdCamera.IsChecked == true;
        VmdExtractButton.IsEnabled = _vmdProject != null
            && Directory.Exists(_vmdOutputDirectory)
            && (extractsModel || extractsCamera);
    }

    private async void ExtractVmd(object? sender, RoutedEventArgs e)
    {
        if (_vmdProject == null || string.IsNullOrWhiteSpace(_vmdPmmPath)) return;
        if (!Directory.Exists(_vmdOutputDirectory))
        {
            await ShowMessage(Tr("保存できません", "Cannot Save", "无法保存"), Tr("保存先フォルダが存在しません。", "The output folder does not exist.", "保存文件夹不存在。"));
            return;
        }
        var selectedModels = VmdModelList.SelectedItems?.OfType<VmdModelRow>().Where(x => x.SourceIndex >= 0).ToArray() ?? [];
        var extractMotion = VmdMotion.IsChecked == true;
        var extractMorph = VmdMorph.IsChecked == true;
        var extractCamera = VmdCamera.IsChecked == true;
        var projectName = Path.GetFileNameWithoutExtension(_vmdPmmPath);

        try
        {
            VmdExtractButton.IsEnabled = false;
            Progress.Value = 20;
            var written = await Task.Run(() =>
            {
                var count = 0;
                if (extractCamera)
                {
                    var options = new CameraMotionExtractionOptions
                    {
                        Camera = true,
                        Light = false,
                        Shadow = false,
                        StartFrame = 0,
                        EndFrame = null
                    };
                    _vmdProject.ExtractCameraMotion(options).Write(Path.Combine(_vmdOutputDirectory, $"{projectName}_Camera.vmd"));
                    count++;
                }

                foreach (var row in selectedModels)
                {
                    var model = _vmdProject.Models[row.SourceIndex];
                    var options = new ModelMotionExtractionOptions
                    {
                        Morph = extractMorph,
                        Motion = extractMotion,
                        Property = extractMotion,
                        StartFrame = 0,
                        EndFrame = null
                    };
                    var motion = model.ExtractModelMotion(options);
                    motion.ModelName = "PmmFileManager";
                    motion.Write(Path.Combine(_vmdOutputDirectory, $"{projectName}_{row.Key}_{SafeName(model.Name ?? "")}.vmd"));
                    count++;
                }
                return count;
            });
            Progress.Value = 100;
            AddLog($"VMD extracted: {_vmdOutputDirectory} / {written} file(s)");
            await ShowMessage(Tr("完了", "Complete", "完成"), Tr($"VMDを{written}件保存しました。", $"Saved {written} VMD file(s).", $"已保存{written}个VMD文件。"));
        }
        catch (Exception ex)
        {
            AddLog(ex.ToString());
            await ShowMessage(Tr("VMD抽出エラー", "VMD Extraction Error", "VMD提取错误"), ex.Message);
        }
        finally
        {
            Progress.Value = 0;
            UpdateVmdExtractorState();
        }
    }
}
