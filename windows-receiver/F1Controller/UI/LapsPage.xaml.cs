using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace F1Controller.UI;

/// <summary>The lap table: one race with its radio, or a track's fastest Time Trial laps.</summary>
public partial class LapsPage : UserControl
{
    public static readonly IValueConverter BarWidth = new ToWidth(200);
    public static readonly IValueConverter ShortBarWidth = new ToWidth(96); // beside Driven with and Date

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

    private sealed class ToWidth(double full) : IValueConverter
    {
        public object Convert(object value, Type t, object p, CultureInfo c) => (double)value * full;
        public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
    }
}
