using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Ofag.ScreenMonitor.Proof;

/// <summary>
/// A real window with a real password box, standing in for the POS sign-in screen.
/// Synthetic content only: no pharmacy name, no customer, no price that means anything.
/// </summary>
public sealed class ProofWindow : Window
{
    public TextBox CustomerName { get; }
    public PasswordBox CashierPassword { get; }

    public ProofWindow()
    {
        Title = "Synthetic counter - screen monitor proof";
        Width = 1024;
        Height = 680;
        MinWidth = 1024;
        MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = 0;
        Top = 0;
        Background = Brushes.White;

        var root = new Grid { Margin = new Thickness(18) };
        for (var i = 0; i < 6; i++) root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var header = new TextBlock
        {
            Text = "OFAG POS - synthetic proof window (no real shop data)",
            FontSize = 20,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 14)
        };
        Grid.SetRow(header, 0);
        root.Children.Add(header);

        var customerLabel = new TextBlock { Text = "Customer", Margin = new Thickness(0, 0, 0, 4) };
        Grid.SetRow(customerLabel, 1);
        root.Children.Add(customerLabel);

        CustomerName = new TextBox
        {
            Text = "Synthetic Customer",
            Width = 420,
            Height = 32,
            HorizontalAlignment = HorizontalAlignment.Left,
            FontSize = 14
        };
        Grid.SetRow(CustomerName, 2);
        root.Children.Add(CustomerName);

        var passwordLabel = new TextBlock { Text = "Cashier password", Margin = new Thickness(0, 12, 0, 4) };
        Grid.SetRow(passwordLabel, 3);
        root.Children.Add(passwordLabel);

        CashierPassword = new PasswordBox
        {
            Password = "PROOF-ONLY-1234",
            Width = 420,
            Height = 32,
            HorizontalAlignment = HorizontalAlignment.Left,
            FontSize = 16
        };
        Grid.SetRow(CashierPassword, 4);
        root.Children.Add(CashierPassword);

        var signIn = new Button { Content = "Sign in", Width = 120, Height = 32, Margin = new Thickness(0, 12, 0, 16) };
        Grid.SetRow(signIn, 5);
        root.Children.Add(signIn);

        var list = new ListView { Height = 300, FontSize = 14 };
        var grid = new GridView();
        grid.Columns.Add(new GridViewColumn { Header = "Item", Width = 320, DisplayMemberBinding = new System.Windows.Data.Binding("Item") });
        grid.Columns.Add(new GridViewColumn { Header = "Qty", Width = 90, DisplayMemberBinding = new System.Windows.Data.Binding("Qty") });
        grid.Columns.Add(new GridViewColumn { Header = "Price", Width = 120, DisplayMemberBinding = new System.Windows.Data.Binding("Price") });
        list.View = grid;

        for (var i = 1; i <= 8; i++)
            list.Items.Add(new { Item = "Synthetic line " + i, Qty = i, Price = "0.00" });

        Grid.SetRow(list, 6);
        root.Children.Add(list);

        Content = root;
    }
}
