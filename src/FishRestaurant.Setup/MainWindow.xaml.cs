using System.Windows;

namespace FishRestaurant.Setup;

public partial class MainWindow
{
    public MainWindow() => InitializeComponent();

    private void OnManagerPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is SetupViewModel vm)
        {
            vm.ManagerPassword = ManagerPassword.Password;
            vm.ManagerConfirm = ManagerConfirm.Password;
        }
    }
}
