using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using F1Controller.Validation;

namespace F1Controller.UI;

/// <summary>The lap table: one race with its radio, or a track's fastest Time Trial laps.</summary>
public partial class LapsPage : UserControl
{
    public static readonly IValueConverter BarWidth = new ToWidth(200);
    public static readonly IValueConverter ShortBarWidth = new ToWidth(96); // beside Driven with and Date

    /// <summary>The user set what a Time Trial lap was driven with.</summary>
    public event Action<LapRow, DrivenWith>? WithChosen;

    public LapsPage() => InitializeComponent();

    /// <param name="keepPlace">The same race grew: don't jump back to the top.</param>
    public void Show(LapsView view, bool keepPlace)
    {
        TitleText.Text = view.Title;
        DetailText.Text = view.Detail;
        BestText.Text = view.BestLap;
        SectorsText.Text = view.BestSectors;
        FirstColumn.Text = view.FirstColumn;
        DrivenColumn.Visibility = DateColumn.Visibility = view.HasDates ? Visibility.Visible : Visibility.Collapsed;
        Rows.ItemsSource = view.Rows;
        if (!keepPlace) Scroll.ScrollToTop();
    }

    private void With_Click(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        var row = (LapRow)button.DataContext;
        var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };
        foreach (var (with, name, icon) in new[] { (DrivenWith.Phone, "Phone", "\uE8EA"), (DrivenWith.Gamepad, "Gamepad", "\uE7FC"), (DrivenWith.Unknown, "Not set", "") })
        {
            var item = new MenuItem { Header = name, Icon = icon, IsChecked = with == row.With };
            item.Click += (_, _) => WithChosen?.Invoke(row, with);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private sealed class ToWidth(double full) : IValueConverter
    {
        public object Convert(object value, Type t, object p, CultureInfo c) => (double)value * full;
        public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
    }
}
