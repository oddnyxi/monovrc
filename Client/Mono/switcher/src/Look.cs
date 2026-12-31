// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MonoVRC;

namespace MonoSwitcher
{
    public static class Look
    {
        static readonly Dictionary<string, Func<string>> from = new Dictionary<string, Func<string>>
        {
            { "Back", () => Spec.Back }, { "Card", () => Spec.Card }, { "Edge", () => Spec.Edge }, { "Top", () => Spec.Top }, { "Deep", () => Spec.Deep },
            { "Accent", () => Spec.Accent }, { "Low", () => Spec.Low }, { "Lit", () => Spec.Lit }, { "Over", () => Spec.Over }, { "Strong", () => Spec.Strong }, { "Pale", () => Spec.Pale },
        };
        static readonly Dictionary<string, SolidColorBrush> brushes = new Dictionary<string, SolidColorBrush>();
        static readonly byte[] sign = Pixels();
        public static readonly Image Sign = new Image { Width = 62, Height = 62 };
        static string now;
        static ResourceDictionary shown;
        static DispatcherTimer turn;

        public static readonly Brush Bright = Still(Spec.Bright), Dim = Still("9a9aa8");

        static Brush Still(string h)
        {
            var b = new SolidColorBrush(Hex(h));
            b.Freeze();
            return b;
        }

        public static Color Hex(string h)
        {
            return (Color)ColorConverter.ConvertFromString("#" + h);
        }

        public static SolidColorBrush Of(string name)
        {
            SolidColorBrush b;
            if (!brushes.TryGetValue(name, out b))
                brushes[name] = b = new SolidColorBrush(Hex(from[name]()));
            return b;
        }

        public static void Into(ResourceDictionary r)
        {
            shown = r;
            foreach (var k in from.Keys)
                r[k] = Copy(Of(k).Color);
            r["Bright"] = Bright;
            r["Dim"] = Dim;
            var parts = (ResourceDictionary)XamlReader.Parse(Parts);
            foreach (var k in parts.Keys)
                r[k] = parts[k];
        }

        public static void Wear(string main, string second, bool slowly)
        {
            main = Palette.Valid(main) ? main : Palette.UsualMain;
            second = Palette.Valid(second) ? second : Palette.UsualSecond;
            if (now == main + second)
                return;
            now = main + second;
            var was = from.Keys.ToDictionary(k => k, k => Of(k).Color);
            Palette.Choose(main, second);
            var to = from.ToDictionary(k => k.Key, k => Hex(k.Value()));
            turn?.Stop();
            if (!slowly)
                Paint(was, to, 1);
            else
            {
                var at = System.Diagnostics.Stopwatch.StartNew();
                var t = turn = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(30) };
                t.Tick += (s, e) =>
                {
                    double k = Math.Min(1, at.ElapsedMilliseconds / 320.0);
                    Paint(was, to, (float)(1 - Math.Pow(1 - k, 3)));
                    if (k >= 1)
                        t.Stop();
                };
                t.Start();
            }

            var p = Palette.Usual ? sign : Palette.Sign(sign);
            Sign.Source = BitmapSource.Create(640, 640, 96, 96, PixelFormats.Bgra32, null, Swap(p), 640 * 4);
        }

        static void Paint(Dictionary<string, Color> was, Dictionary<string, Color> to, float k)
        {
            Func<byte, byte, byte> mix = (a, b) => (byte)Math.Round(a + (b - a) * k);
            foreach (var n in to.Keys)
            {
                var c = Color.FromRgb(mix(was[n].R, to[n].R), mix(was[n].G, to[n].G), mix(was[n].B, to[n].B));
                Of(n).Color = c;
                if (shown != null)
                    shown[n] = Copy(c);
            }
        }

        static Brush Copy(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        static byte[] Pixels()
        {
            var d = BitmapDecoder.Create(new System.IO.MemoryStream(Edition.Resource("logo")), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            var b = new byte[640 * 640 * 4];
            new FormatConvertedBitmap(d.Frames[0], PixelFormats.Bgra32, null, 0).CopyPixels(b, 640 * 4, 0);
            return Swap(b);
        }

        static byte[] Swap(byte[] b)
        {
            var o = (byte[])b.Clone();
            for (int i = 0; i < o.Length; i += 4)
            {
                o[i] = b[i + 2];
                o[i + 2] = b[i];
            }
            return o;
        }

        public static TextBlock Text(string s, double size, Brush b = null, bool strong = false, bool wrap = false)
        {
            return new TextBlock { Text = s, FontSize = size, Foreground = b ?? Bright, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis };
        }

        public static T At<T>(this T e, double left = 0, double top = 0, double right = 0, double bottom = 0) where T : FrameworkElement
        {
            e.Margin = new Thickness(left, top, right, bottom);
            return e;
        }

        public static T In<T>(this T e, Panel p, int column = 0, int row = 0) where T : UIElement
        {
            Grid.SetColumn(e, column);
            Grid.SetRow(e, row);
            p.Children.Add(e);
            return e;
        }

        public static Button Key(string text, Action act, bool main = false, double h = 52)
        {
            var b = new Button { Content = text, Height = h, FontSize = main ? 22 : 15.5, Cursor = Cursors.Hand };
            b.SetResourceReference(FrameworkElement.StyleProperty, main ? "Main" : "Key");
            b.Click += (s, e) => act();
            return b;
        }

        public static ToggleButton Switch(string name, string about, bool on, Action<bool> act)
        {
            var g = new StackPanel();
            g.Children.Add(Text(name, 17, null, true));
            g.Children.Add(Text(about, 14, Dim).At(0, 3));
            var t = new ToggleButton { Content = g, IsChecked = on, Cursor = Cursors.Hand };
            System.Windows.Automation.AutomationProperties.SetName(t, name);
            t.SetResourceReference(FrameworkElement.StyleProperty, "Switch");
            t.Checked += (s, e) => act(true);
            t.Unchecked += (s, e) => act(false);
            return t;
        }

        const string Parts = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Style x:Key='Ring'><Setter Property='Control.Template'><Setter.Value><ControlTemplate><Rectangle Margin='-3' RadiusX='11' RadiusY='11' StrokeThickness='2' Stroke='{DynamicResource Pale}'/></ControlTemplate></Setter.Value></Setter></Style>
  <Style x:Key='Key' TargetType='Button'>
    <Setter Property='Foreground' Value='{DynamicResource Bright}'/><Setter Property='FontWeight' Value='SemiBold'/><Setter Property='FocusVisualStyle' Value='{DynamicResource Ring}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
      <Grid><Border CornerRadius='8' Background='{DynamicResource Card}' BorderBrush='{DynamicResource Edge}' BorderThickness='1.5'/>
        <Border x:Name='o' CornerRadius='8' Background='{DynamicResource Over}' BorderBrush='{DynamicResource Accent}' BorderThickness='1.5' Opacity='0'/>
        <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' Margin='14,0'/></Grid>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Trigger.EnterActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='o' Storyboard.TargetProperty='Opacity' To='.75' Duration='0:0:.12'/></Storyboard></BeginStoryboard></Trigger.EnterActions><Trigger.ExitActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='o' Storyboard.TargetProperty='Opacity' To='0' Duration='0:0:.2'/></Storyboard></BeginStoryboard></Trigger.ExitActions></Trigger>
        <Trigger Property='IsPressed' Value='True'><Setter TargetName='o' Property='Background' Value='{DynamicResource Lit}'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.45'/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Main' TargetType='Button'>
    <Setter Property='Foreground' Value='White'/><Setter Property='FontWeight' Value='Bold'/><Setter Property='FocusVisualStyle' Value='{DynamicResource Ring}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
      <Grid><Border CornerRadius='10,10,10,26' Background='{DynamicResource Lit}' BorderBrush='{DynamicResource Accent}' BorderThickness='2'/>
        <Border x:Name='o' CornerRadius='10,10,10,26' Background='{DynamicResource Strong}' BorderBrush='{DynamicResource Accent}' BorderThickness='2' Opacity='.35'/>
        <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' Margin='20,0'/></Grid>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Trigger.EnterActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='o' Storyboard.TargetProperty='Opacity' To='1' Duration='0:0:.12'/></Storyboard></BeginStoryboard></Trigger.EnterActions><Trigger.ExitActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='o' Storyboard.TargetProperty='Opacity' To='.35' Duration='0:0:.2'/></Storyboard></BeginStoryboard></Trigger.ExitActions></Trigger>
        <Trigger Property='IsPressed' Value='True'><Setter TargetName='o' Property='Background' Value='{DynamicResource Low}'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.45'/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Bare' TargetType='Button'>
    <Setter Property='Foreground' Value='{DynamicResource Dim}'/><Setter Property='FocusVisualStyle' Value='{DynamicResource Ring}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
      <Border x:Name='o' CornerRadius='8' Background='Transparent'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' Margin='10,0'/></Border>
      <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='o' Property='Background' Value='{DynamicResource Over}'/><Setter Property='Foreground' Value='{DynamicResource Bright}'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Row' TargetType='RadioButton'>
    <Setter Property='FocusVisualStyle' Value='{DynamicResource Ring}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RadioButton'>
      <Grid Background='Transparent'><Border x:Name='g' CornerRadius='8,8,8,24' Background='{DynamicResource Card}' Opacity='.75'/>
        <Border x:Name='o' CornerRadius='8,8,8,24' Background='{DynamicResource Over}' Opacity='0'/>
        <Border x:Name='s' CornerRadius='8,8,8,24' BorderBrush='{DynamicResource Accent}' BorderThickness='2' Opacity='0'><Border CornerRadius='6,6,6,22' Background='{DynamicResource Lit}' Opacity='.45'/></Border>
        <ContentPresenter Margin='22,0,16,0' VerticalAlignment='Center'/></Grid>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='o' Property='Opacity' Value='.6'/></Trigger>
        <Trigger Property='IsChecked' Value='True'><Setter TargetName='s' Property='Opacity' Value='1'/></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Switch' TargetType='ToggleButton'>
    <Setter Property='FocusVisualStyle' Value='{DynamicResource Ring}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ToggleButton'>
      <Grid MinHeight='74'><Border CornerRadius='8' Background='{DynamicResource Card}'/><Border x:Name='o' CornerRadius='8' Background='{DynamicResource Over}' Opacity='0'/>
        <DockPanel Margin='20,12'>
          <Grid DockPanel.Dock='Right' Width='58' Height='30' Margin='16,0,0,0'>
            <Border CornerRadius='15' Background='{DynamicResource Deep}' BorderBrush='{DynamicResource Edge}' BorderThickness='1.5'/>
            <Border x:Name='t' CornerRadius='15' Background='{DynamicResource Low}' Opacity='0'/>
            <Ellipse Width='20' Height='20' HorizontalAlignment='Left' Margin='5,0,0,0' Fill='{DynamicResource Accent}'><Ellipse.RenderTransform><TranslateTransform x:Name='k'/></Ellipse.RenderTransform></Ellipse>
          </Grid><ContentPresenter VerticalAlignment='Center'/></DockPanel></Grid>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='o' Property='Opacity' Value='.5'/></Trigger>
        <Trigger Property='IsChecked' Value='True'><Trigger.EnterActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='k' Storyboard.TargetProperty='X' To='28' Duration='0:0:.14'/><DoubleAnimation Storyboard.TargetName='t' Storyboard.TargetProperty='Opacity' To='1' Duration='0:0:.14'/></Storyboard></BeginStoryboard></Trigger.EnterActions><Trigger.ExitActions><BeginStoryboard><Storyboard><DoubleAnimation Storyboard.TargetName='k' Storyboard.TargetProperty='X' To='0' Duration='0:0:.14'/><DoubleAnimation Storyboard.TargetName='t' Storyboard.TargetProperty='Opacity' To='0' Duration='0:0:.14'/></Storyboard></BeginStoryboard></Trigger.ExitActions></Trigger>
      </ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style TargetType='TextBox'><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TextBox'>
      <Border x:Name='e' CornerRadius='8' Background='{DynamicResource Deep}' BorderBrush='{DynamicResource Edge}' BorderThickness='1.5'><ScrollViewer x:Name='PART_ContentHost' Margin='14,0' VerticalAlignment='Center' HorizontalScrollBarVisibility='Hidden' VerticalScrollBarVisibility='Hidden'/></Border>
      <ControlTemplate.Triggers><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='e' Property='BorderBrush' Value='{DynamicResource Accent}'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
  <Style x:Key='Thumb' TargetType='Thumb'><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Thumb'><Border CornerRadius='3' Background='{DynamicResource Low}'/></ControlTemplate></Setter.Value></Setter></Style>
  <Style TargetType='ScrollBar'><Setter Property='Width' Value='6'/><Setter Property='MinWidth' Value='6'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
      <Grid><Border CornerRadius='3' Background='{DynamicResource Card}'/><Track x:Name='PART_Track' IsDirectionReversed='True'><Track.Thumb><Thumb Style='{DynamicResource Thumb}'/></Track.Thumb></Track></Grid></ControlTemplate></Setter.Value></Setter></Style>
</ResourceDictionary>";
    }
}
