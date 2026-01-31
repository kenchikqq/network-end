using System;
using System.Threading;
using System.Windows;

namespace networ1._1;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private void Server_Click(object sender, RoutedEventArgs e)
    {
        var dispatcher = Dispatcher;
        var thread = new Thread(() =>
        {
            try
            {
                Server.Run();
            }
            catch (Exception ex)
            {
                dispatcher.Invoke(() => MessageBox.Show(ex.Message, "Ошибка сервера"));
            }
        })
        {
            IsBackground = true
        };
        thread.Start();
        MessageBox.Show("Сервер запущен на порту 8080.", "Сервер");
    }

    private void Client_Click(object sender, RoutedEventArgs e)
    {
        var chatWindow = new ChatWindow();
        chatWindow.Show();
    }
}
