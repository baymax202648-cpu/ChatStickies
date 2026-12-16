using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ChatStickies
{
    public class AiSettingsWindow : Window
    {
        private readonly CheckBox _chkEnable;
        private readonly TextBox _urlBox;
        private readonly TextBox _modelBox;
        private readonly PasswordBox _keyBox;
        private readonly AppState _state;

        public AiSettingsWindow(AppState state)
        {
            _state = state;

            Title = "AI 精炼增强设置（可选）";
            Width = 460;
            Height = 365;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#161922"));
            Foreground = Brushes.White;
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");

            StackPanel root = new StackPanel { Margin = new Thickness(18) };
            Content = root;

            root.Children.Add(new TextBlock
            {
                Text = "AI 精炼引擎设置（兼容 OpenAI / DeepSeek / 通义 / Ollama）",
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White
            });

            root.Children.Add(new TextBlock
            {
                Text = "不配置时默认使用内置「本地智能精炼引擎」，零延迟离线可用；配置大模型 API 后，超长口语化表达的精准改写和 10 字核心提炼效果会更极致。",
                FontSize = 11.5,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#9AA4B2")),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 12)
            });

            _chkEnable = new CheckBox
            {
                Content = "启用大模型 API 进行「精准需求」与「10字核心」提炼",
                IsChecked = state.UseAiApi,
                Foreground = Brushes.White,
                Margin = new Thickness(0, 0, 0, 12)
            };
            root.Children.Add(_chkEnable);

            // Quick presets
            StackPanel presetRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            presetRow.Children.Add(MakePresetBtn("DeepSeek", "https://api.deepseek.com/v1/chat/completions", "deepseek-chat"));
            presetRow.Children.Add(MakePresetBtn("硅基流动", "https://api.siliconflow.cn/v1/chat/completions", "Qwen/Qwen2.5-7B-Instruct"));
            presetRow.Children.Add(MakePresetBtn("本地 Ollama", "http://localhost:11434/v1/chat/completions", "qwen2.5:7b"));
            root.Children.Add(presetRow);

            root.Children.Add(MakeLabel("接口地址（Chat Completions URL）："));
            _urlBox = MakeInputBox(state.AiApiUrl);
            root.Children.Add(_urlBox);

            root.Children.Add(MakeLabel("模型名称（Model）："));
            _modelBox = MakeInputBox(state.AiModel);
            root.Children.Add(_modelBox);

            root.Children.Add(MakeLabel("API Key（本地 Ollama 可随便填 ollama）："));
            _keyBox = new PasswordBox
            {
                Password = state.AiApiKey ?? "",
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1E2330")),
                Foreground = Brushes.White,
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#353D52")),
                Padding = new Thickness(6, 5, 6, 5),
                Margin = new Thickness(0, 2, 0, 14)
            };
            root.Children.Add(_keyBox);

            StackPanel btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Button btnCancel = new Button
            {
                Content = "取消",
                Padding = new Thickness(14, 6, 14, 6),
                Margin = new Thickness(0, 0, 8, 0),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#262B3A")),
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            btnCancel.Click += delegate { DialogResult = false; Close(); };

            Button btnSave = new Button
            {
                Content = "保存设置",
                Padding = new Thickness(16, 6, 16, 6),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#3B82F6")),
                Foreground = Brushes.White,
                FontWeight = FontWeights.SemiBold,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            btnSave.Click += delegate
            {
                _state.UseAiApi = _chkEnable.IsChecked == true;
                _state.AiApiUrl = _urlBox.Text != null ? _urlBox.Text.Trim() : "";
                _state.AiModel = _modelBox.Text != null ? _modelBox.Text.Trim() : "";
                _state.AiApiKey = _keyBox.Password != null ? _keyBox.Password.Trim() : "";
                DialogResult = true;
                Close();
            };

            btnRow.Children.Add(btnCancel);
            btnRow.Children.Add(btnSave);
            root.Children.Add(btnRow);
        }

        private Button MakePresetBtn(string label, string url, string model)
        {
            Button b = new Button
            {
                Content = label,
                FontSize = 11,
                Padding = new Thickness(8, 3, 8, 3),
                Margin = new Thickness(0, 0, 6, 0),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#252B3B")),
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#CBD5E1")),
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            b.Click += delegate
            {
                _urlBox.Text = url;
                _modelBox.Text = model;
                _chkEnable.IsChecked = true;
            };
            return b;
        }

        private TextBlock MakeLabel(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 11.5,
                Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#C5CEDB")),
                Margin = new Thickness(0, 4, 0, 0)
            };
        }

        private TextBox MakeInputBox(string value)
        {
            return new TextBox
            {
                Text = value ?? "",
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1E2330")),
                Foreground = Brushes.White,
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#353D52")),
                Padding = new Thickness(6, 5, 6, 5),
                Margin = new Thickness(0, 2, 0, 6)
            };
        }
    }
}
