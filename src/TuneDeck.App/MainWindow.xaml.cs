using System.Windows;
using TuneDeck.Core;

namespace TuneDeck.App;

/// <summary>Main window. Device browsing arrives in step 2.</summary>
public partial class MainWindow : Window
{
    /// <summary>Creates the window with no player connected.</summary>
    public MainWindow()
    {
        InitializeComponent();
        Title = Product.WindowTitle(deviceName: null);
    }
}
