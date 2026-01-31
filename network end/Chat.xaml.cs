using System;
using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Input;

namespace networ1._1;

public partial class ChatWindow : Window
{
    private TcpClient? _client;
    private NetworkStream? _stream;
    private UdpClient? _udpClient;
    private Thread? _readThread;
    private Thread? _udpThread;
    private string? _serverHost;
    private int _udpPort = 8081;
    private readonly ObservableCollection<string> _messages = new();
    private readonly ConcurrentDictionary<string, byte> _onlineNames = new();
    private string _myName = "";
    private const int HttpPort = 8082;
    private static readonly HttpClient HttpClient = new();

    public ChatWindow()
    {
        InitializeComponent();
        MessagesList.ItemsSource = _messages;
    }

    private void Connect_Click(object sender, RoutedEventArgs e)
    {
        if (_client != null)
        {
            _client.Close();
            _udpClient?.Close();
            _client = null;
            _stream = null;
            _udpClient = null;
            ConnectBtn.Content = "Подключиться";
            SendBtn.IsEnabled = false;
            WeatherBtn.IsEnabled = false;
            StatsBtn.IsEnabled = false;
            AddressBox.IsEnabled = true;
            NameBox.IsEnabled = true;
            _onlineNames.Clear();
            UpdateOnlineCount();
            return;
        }

        string[] parts = AddressBox.Text.Trim().Split(':');
        if (parts.Length != 2 || !int.TryParse(parts[1], out int tcpPort))
        {
            MessageBox.Show("Введите адрес в формате 127.0.0.1:8080", "Ошибка");
            return;
        }

        string name = NameBox.Text?.Trim() ?? "";
        if (string.IsNullOrEmpty(name))
        {
            MessageBox.Show("Введите имя", "Ошибка");
            return;
        }

        _serverHost = parts[0].Trim();

        try
        {
            _myName = name;
            _client = new TcpClient();
            _client.Connect(_serverHost, tcpPort);
            _stream = _client.GetStream();

            MessageHelper.SendMessage(_stream, name);

            _udpClient = new UdpClient(0);
            _udpThread = new Thread(UdpReadLoop) { IsBackground = true };
            _udpThread.Start();
            System.Threading.Thread.Sleep(100);

            byte[] nameBytes = Encoding.UTF8.GetBytes(name);
            _udpClient.Send(nameBytes, nameBytes.Length, _serverHost, _udpPort);

            _onlineNames[name] = 0;
            UpdateOnlineCount();

            _readThread = new Thread(ReadLoop) { IsBackground = true };
            _readThread.Start();

            ConnectBtn.Content = "Отключиться";
            SendBtn.IsEnabled = true;
            WeatherBtn.IsEnabled = true;
            StatsBtn.IsEnabled = true;
            AddressBox.IsEnabled = false;
            NameBox.IsEnabled = false;
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка подключения");
        }
    }

    private void ReadLoop()
    {
        try
        {
            while (_stream != null)
            {
                string? msg = MessageHelper.ReceiveMessage(_stream);
                if (msg == null) break;
                Dispatcher.Invoke(() => _messages.Add(msg));
            }
        }
        catch { }
    }

    private void UdpReadLoop()
    {
        if (_udpClient == null) return;
        try
        {
            while (_udpClient != null)
            {
                IPEndPoint from = new IPEndPoint(IPAddress.Any, 0);
                byte[] received = _udpClient.Receive(ref from);
                string msg = Encoding.UTF8.GetString(received).Trim();
                if (string.IsNullOrEmpty(msg)) continue;

                if (msg.StartsWith("LIST:"))
                {
                    _onlineNames.Clear();
                    _onlineNames[_myName] = 0;
                    string namesPart = msg.Substring(5).Trim();
                    if (!string.IsNullOrEmpty(namesPart))
                    {
                        foreach (var n in namesPart.Split(','))
                        {
                            var trimmed = n.Trim();
                            if (!string.IsNullOrEmpty(trimmed))
                                _onlineNames[trimmed] = 0;
                        }
                    }
                    Dispatcher.Invoke(() =>
                    {
                        UpdateOnlineCount();
                        _messages.Add($"[Онлайн: {_onlineNames.Count} пользователей]");
                    });
                }
                else if (msg.EndsWith(" ONLINE"))
                {
                    string n = msg.Substring(0, msg.Length - 7).Trim();
                    _onlineNames[n] = 0;
                    Dispatcher.Invoke(() =>
                    {
                        _messages.Add(msg);
                        UpdateOnlineCount();
                    });
                }
                else if (msg.EndsWith(" OFFLINE"))
                {
                    string n = msg.Substring(0, msg.Length - 8).Trim();
                    _onlineNames.TryRemove(n, out _);
                    Dispatcher.Invoke(() =>
                    {
                        _messages.Add(msg);
                        UpdateOnlineCount();
                    });
                }
            }
        }
        catch { }
    }

    private void UpdateOnlineCount()
    {
        OnlineText.Text = $"Онлайн: {_onlineNames.Count}";
    }

    private void Send_Click(object sender, RoutedEventArgs e)
    {
        SendMessage();
    }

    private void Input_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            SendMessage();
    }

    private void SendMessage()
    {
        string text = InputBox.Text?.Trim() ?? "";
        if (string.IsNullOrEmpty(text) || _stream == null) return;

        try
        {
            MessageHelper.SendMessage(_stream, text);
            InputBox.Clear();
        }
        catch
        {
            MessageBox.Show("Ошибка отправки");
        }
    }

    private async void Weather_Click(object sender, RoutedEventArgs e)
    {
        if (_stream == null) return;
        try
        {
            string url = "https://api.open-meteo.com/v1/forecast?latitude=55.7558&longitude=37.6173&current=temperature_2m,weather_code";
            var response = await HttpClient.GetStringAsync(url);
            using var doc = JsonDocument.Parse(response);
            var root = doc.RootElement;
            var cur = root.GetProperty("current");
            double temp = cur.GetProperty("temperature_2m").GetDouble();
            int code = cur.GetProperty("weather_code").GetInt32();
            string text = $"Погода (Москва): {temp} °C, код погоды {code}";
            MessageHelper.SendMessage(_stream, text);
            Dispatcher.Invoke(() => _messages.Add(text));
        }
        catch (Exception ex)
        {
            MessageBox.Show("Ошибка погоды: " + ex.Message);
        }
    }

    private async void Stats_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_serverHost)) return;
        try
        {
            string url = $"http://{_serverHost}:{HttpPort}/api/stats";
            var response = await HttpClient.GetStringAsync(url);
            using var doc = JsonDocument.Parse(response);
            var root = doc.RootElement;
            int users = root.GetProperty("connectedUsers").GetInt32();
            long messages = root.GetProperty("totalMessages").GetInt64();
            MessageBox.Show($"Подключено пользователей: {users}\nВсего сообщений в чате: {messages}", "Статистика чата");
        }
        catch (Exception ex)
        {
            MessageBox.Show("Ошибка статистики: " + ex.Message);
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _udpClient?.Close();
        _client?.Close();
        base.OnClosed(e);
    }
}
