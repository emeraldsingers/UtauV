using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using OpenUtau.App.ViewModels;
using OpenUtau.Colors;
using OpenUtau.Core;
using OpenUtau.Core.Util;

namespace OpenUtau.App.Views {
    public partial class PreferencesDialog : Window {
        private PreferencesViewModel? viewModel => this.DataContext as PreferencesViewModel;   

        public PreferencesDialog() {
            InitializeComponent();
            Closed += (_, _) => viewModel?.Dispose();
        }

        void OnMetronomeSliderPointerPressed(object? sender, PointerPressedEventArgs e) {
            if (sender is not Slider slider || viewModel == null) {
                return;
            }
            var point = e.GetCurrentPoint(slider);
            if (!point.Properties.IsRightButtonPressed) {
                return;
            }
            switch (slider.Tag as string) {
                case "MetronomeVolume":
                    viewModel.ResetMetronomeVolume();
                    break;
                case "MetronomeHighFrequency":
                    viewModel.ResetMetronomeHighFrequency();
                    break;
                case "MetronomeLowFrequency":
                    viewModel.ResetMetronomeLowFrequency();
                    break;
            }
            e.Handled = true;
        }

        void OpenSingersFolder(object sender, RoutedEventArgs e) {
            try {
                Directory.CreateDirectory(viewModel!.SingerPath);
                OS.OpenFolder(viewModel!.SingerPath);
            } catch (Exception ex) {
                DocManager.Inst.ExecuteCmd(new ErrorMessageNotification(ex));
            }
        }

        void OpenAddlSingersFolder(object sender, RoutedEventArgs e) {
            try {
                if (Directory.Exists(viewModel!.AdditionalSingersPath)) {
                    OS.OpenFolder(viewModel!.AdditionalSingersPath);
                }
            } catch (Exception ex) {
                DocManager.Inst.ExecuteCmd(new ErrorMessageNotification(ex));
            }
        }

        void ResetAddlSingersPath(object sender, RoutedEventArgs e) {
            viewModel!.SetAddlSingersPath(string.Empty);
        }

        async void SelectAddlSingersPath(object sender, RoutedEventArgs e) {
            var path = await FilePicker.OpenFolderAboutSinger(this, "prefs.paths.addlsinger");
            if (string.IsNullOrEmpty(path)) {
                return;
            }
            if (Directory.Exists(path)) {
                viewModel!.SetAddlSingersPath(path);
            }
        }

        void OpenAddlResamplersFolder(object sender, RoutedEventArgs e) {
            try {
                if (Directory.Exists(viewModel!.AdditionalResamplersPath)) {
                    OS.OpenFolder(viewModel.AdditionalResamplersPath);
                }
            } catch (Exception ex) {
                DocManager.Inst.ExecuteCmd(new ErrorMessageNotification(ex));
            }
        }

        void ResetAddlResamplersPath(object sender, RoutedEventArgs e) {
            viewModel!.SetAddlResamplersPath(string.Empty);
        }

        async void SelectAddlResamplersPath(object sender, RoutedEventArgs e) {
            var path = await FilePicker.OpenFolder(this, "prefs.paths.addlresampler", null);
            if (string.IsNullOrEmpty(path)) {
                return;
            }
            if (Directory.Exists(path)) {
                viewModel!.SetAddlResamplersPath(path);
            }
        }

        async void ReloadSingers(object sender, RoutedEventArgs e) {
            LoadingWindow.BeginLoading(this);
            await Task.Run(() => {
                SingerManager.Inst.SearchAllSingers();
            });
            DocManager.Inst.ExecuteCmd(new SingersRefreshedNotification());
            LoadingWindow.EndLoading();
        }

        void ResetVLabelerPath(object sender, RoutedEventArgs e) {
            viewModel!.SetVLabelerPath(string.Empty);
        }

        async void SelectVLabelerPath(object sender, RoutedEventArgs e) {
            var type = OS.IsWindows() ? FilePicker.EXE : OS.IsMacOS() ? FilePicker.APP : FilePickerFileTypes.All;
            var path = await FilePicker.OpenFile(this, "prefs.advanced.vlabelerpath", type);
            if (string.IsNullOrEmpty(path)) {
                return;
            }
            if (OS.AppExists(path)) {
                viewModel!.SetVLabelerPath(path);
            }
        }

        void ResetSetParamPath(object sender, RoutedEventArgs e) {
            viewModel!.SetSetParamPath(string.Empty);
        }

        async void SelectSetParamPath(object sender, RoutedEventArgs e) {
            var path = await FilePicker.OpenFile(this, "prefs.otoeditor.setparampath", FilePicker.EXE);
            if (string.IsNullOrEmpty(path)) {
                return;
            }
            if (File.Exists(path)) {
                viewModel!.SetSetParamPath(path);
            }
        }

        async void SelectBackgroundImage(object sender, RoutedEventArgs e) {
            var path = await FilePicker.OpenFile(this, "prefs.appearance.bgimage.select", FilePicker.ImageFiles);
            if (!string.IsNullOrEmpty(path)) {
                viewModel!.SetBackgroundImage(path);
            }
        }

        void ResetBackgroundImage(object sender, RoutedEventArgs e) {
            viewModel!.ResetBackgroundImage();
        }

        async void SelectUiFont(object sender, RoutedEventArgs e) {
            var path = await FilePicker.OpenFile(this, "prefs.appearance.customfont.select", FilePicker.FontFiles);
            if (!string.IsNullOrEmpty(path) && UiFontManager.IsSupportedFontPath(path)) {
                viewModel!.SetUiFontPath(path);
            }
        }

        void ResetUiFont(object sender, RoutedEventArgs e) {
            viewModel!.ResetUiFont();
        }

        void ResetNoteFont(object sender, RoutedEventArgs e) {
            viewModel!.ResetNoteFont();
        }

        void ResetFfmpegPath(object sender, RoutedEventArgs e) {
            ((PreferencesViewModel)DataContext!).SetFfmpegPath(string.Empty);
        }

        async void SelectFfmpegPath(object sender, RoutedEventArgs e) {
            var type = OS.IsWindows() ? FilePicker.EXE : OS.IsMacOS() ? FilePicker.APP : FilePickerFileTypes.All;
            var path = await FilePicker.OpenFile(this, "prefs.advanced.ffmpegpath", type);
            if (!string.IsNullOrEmpty(path) && File.Exists(path)) {
                ((PreferencesViewModel)DataContext!).SetFfmpegPath(path);
            }
        }

        void DetectFfmpegPath(object sender, RoutedEventArgs e) {
            string ffmpegPath = OS.WhereIs(OS.IsWindows() ? "ffmpeg.exe" : "ffmpeg");
            if (!string.IsNullOrEmpty(ffmpegPath)) {
                ((PreferencesViewModel)DataContext!).SetFfmpegPath(ffmpegPath);
            }
        }

        void ResetWinePath(object sender, RoutedEventArgs e) {
            ((PreferencesViewModel)DataContext!).SetWinePath(string.Empty);
        }

        async void SelectWinePath(object sender, RoutedEventArgs e) {
            var path = await FilePicker.OpenFile(this, "prefs.advanced.winepath", FilePicker.UnixExecutable);
            if (string.IsNullOrEmpty(path)) {
                return;
            }
            if (File.Exists(path)) {
                ((PreferencesViewModel)DataContext!).SetWinePath(path);
            }
        }

        void DetectWinePath(object sender, RoutedEventArgs e) {
            string winePath = OS.FindWine();

            if (string.IsNullOrEmpty(winePath)) {
                return;
            }

            ((PreferencesViewModel)DataContext!).SetWinePath(winePath);
        }

        void OpenCustomThemeEditor(object sender, RoutedEventArgs e) {
            if (CustomTheme.IsPackageTheme(viewModel!.ThemeName)) return;
            ThemeEditorWindow.Show(CustomTheme.Themes[viewModel!.ThemeName]);
        }

        void OnCustomThemeCreate(object sender, RoutedEventArgs e) {
            var dialog = new TypeInDialog {
                Title = ThemeManager.GetString("prefs.appearance.customtheme.create.title")
            };
            dialog.SetPrompt(ThemeManager.GetString("prefs.appearance.customtheme.create.prompt"));
            dialog.onFinish = s => {
                if (string.IsNullOrEmpty(s)) {
                    MessageBox.ShowModal(this, 
                        ThemeManager.GetString("prefs.appearance.customtheme.create.empty"),
                        ThemeManager.GetString("prefs.appearance.customtheme.create.title"));
                    return;
                }

                string filename = string.Join("", s.Where(c => Char.IsLetterOrDigit(c) || c == ' '))
                                        .Replace(" ", "-").ToLower() + ".yaml";

                var themeYaml = new CustomTheme.ThemeYaml { Name = s };

                File.WriteAllText(Path.Join(PathManager.Inst.ThemesPath, filename),
                    Yaml.DefaultSerializer.Serialize(themeYaml));
                viewModel!.RefreshThemes();
            };
            dialog.ShowDialog(this);
        }

        async void OnCustomThemeDelete(object sender, RoutedEventArgs e) {
            if (CustomTheme.IsPackageTheme(viewModel!.ThemeName)) return;
            var result = await MessageBox.Show(
                this,
                ThemeManager.GetString("prefs.appearance.customtheme.delete.message"),
                ThemeManager.GetString("prefs.appearance.customtheme.delete.title"),
                MessageBox.MessageBoxButtons.YesNo);
            if (result == MessageBox.MessageBoxResult.Yes) {
                string previousTheme = viewModel!.ThemeItems.TakeWhile(x => x != viewModel!.ThemeName).LastOrDefault()!;
                File.Delete(CustomTheme.Themes[viewModel!.ThemeName]);
                viewModel!.RefreshThemes();
                viewModel!.ThemeName = previousTheme;
            }
        }

        async void OnCustomThemeImport(object sender, RoutedEventArgs e) {
            var path = await FilePicker.OpenFile(this, "prefs.appearance.customtheme.import.title", FilePicker.YamlFiles);
            if (string.IsNullOrEmpty(path)) {
                return;
            }
            try {
                Yaml.DefaultDeserializer.Deserialize<CustomTheme.ThemeYaml>(File.ReadAllText(path, Encoding.UTF8));
                Directory.CreateDirectory(PathManager.Inst.ThemesPath);
                string dest = Path.Join(PathManager.Inst.ThemesPath, Path.GetFileName(path));
                File.Copy(path, dest, true);
                viewModel!.RefreshThemes();
                string? imported = CustomTheme.Themes.FirstOrDefault(kv => kv.Value == dest).Key;
                if (imported != null) {
                    viewModel!.ThemeName = imported;
                }
            } catch (Exception ex) {
                await MessageBox.ShowError(this, ex, ThemeManager.GetString("prefs.appearance.customtheme.import.failed"));
            }
        }

        void OpenSingerThemeEditor(object? sender, RoutedEventArgs e) {
            SingerThemeEditorWindow.Open();
        }
    }
}
