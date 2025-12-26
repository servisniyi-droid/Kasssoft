

using BarcodeScanner.Properties;
using BarcodeScannerApp;
using IWshRuntimeLibrary;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Management;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

public class UsbDeviceInfo
{
    public string VID { get; set; }
    public string PID { get; set; }
    public string DisplayName => $"{VID}/{PID}";
}

public class StartupShortcut
{
    public static bool CreateStartupShortcut()
    {
        try
        {
            string appPath = Assembly.GetEntryAssembly().Location;
            string startupFolder = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            string shortcutPath = Path.Combine(startupFolder, $"{Path.GetFileNameWithoutExtension(appPath)}.lnk");

            WshShell shell = new WshShell();
            IWshShortcut shortcut = (IWshShortcut)shell.CreateShortcut(shortcutPath);

            shortcut.TargetPath = appPath;
            shortcut.WorkingDirectory = Path.GetDirectoryName(appPath);
            shortcut.Description = "Start application on system startup";
            shortcut.Save();

            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message);
            return false;
        }
    }

    public static bool RemoveStartupShortcut()
    {
        try
        {
            string appName = Path.GetFileNameWithoutExtension(Assembly.GetEntryAssembly().Location);
            string shortcutPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), $"{appName}.lnk");

            if (System.IO.File.Exists(shortcutPath))
            {
                System.IO.File.Delete(shortcutPath);
            }

            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message);
            return false;
        }
    }
}

namespace BarcodeScanner
{
    public partial class Hid2Com : Window
    {
        private SerialPort _serialPort;

        public Hid2Com()
        {
            InitializeComponent();

            var transparentBitmap = new WriteableBitmap(16, 16, 96, 96, PixelFormats.Bgra32, null);
            this.Icon = transparentBitmap;

            chkFilter.IsChecked = Settings.Default.EnableFilter;
            chkLogging.IsChecked = Settings.Default.EnableLogging;
            chkAutorun.IsChecked = Settings.Default.EnableAutorun;

            PopulateComPortList();
            LoadSavedComPort();
            RefreshDeviceList();
            LoadSavedSetting();

            this.Closing += Hid2Com_Closing;
        }

        private void chkFilter_Checked(object sender, RoutedEventArgs e)
        {
            Settings.Default.EnableFilter = chkFilter.IsChecked ?? false;
            Settings.Default.Save();
            var mainWindow = Application.Current.MainWindow as MainWindow;
            mainWindow?.UpdateFilterCheck(chkFilter.IsChecked ?? false);

            if (chkFilter.IsChecked == true)
            {
                Status.Text = "Фильтр включен";
            }
            else
            {
                Status.Text = "Фильтр отключен";
            }
        }

        private void chkLogging_Checked(object sender, RoutedEventArgs e)
        {
            Properties.Settings.Default.EnableLogging = chkLogging.IsChecked ?? false;
            Properties.Settings.Default.Save();
            var mainWindow = Application.Current.MainWindow as MainWindow;
            mainWindow?.UpdateLog(chkLogging.IsChecked ?? false);

            if (chkLogging.IsChecked == true)
            {
                Status.Text = "Логирование включено";
            }
            else
            {
                Status.Text = "Логирование отключено";
            }
        }

        private async void chkAutorun_Checked(object sender, RoutedEventArgs e)
        {
            Settings.Default.EnableAutorun = chkAutorun.IsChecked ?? false;
            Settings.Default.Save();
            await Task.Delay(100);
            if (StartupShortcut.CreateStartupShortcut())
            {
                Status.Text = "Автозапуск включен";
            }
            else
            {
                Status.Text = "Не удалось добавить в автозагрузку";
            }
        }

        private async void chkAutorun_Unchecked(object sender, RoutedEventArgs e)
        {
            Settings.Default.EnableAutorun = chkAutorun.IsChecked ?? false;
            Settings.Default.Save();
            await Task.Delay(100);
            if (StartupShortcut.RemoveStartupShortcut())
            {
                Status.Text = "Автозапуск отключен";
            }
            else
            {
                Status.Text = "Не удалось удалить из автозагрузки";
            }
        }

        private async void DownloadButton_Click(object sender, RoutedEventArgs e)
        {
            string fileUrl = @"https://www.dropbox.com/scl/fi/qnyq6b2sbuih3lv6txcx7/Setup_com0com_v3.0_x64_signed.exe?rlkey=ebglpieku10kwuqhapzi320aq&st=ijlsd61e&dl=1";

            MessageBoxResult result = MessageBox.Show("Установить com0com? При установке отметьте четвертый\nпункт COM# < - > COM#", "", MessageBoxButton.YesNo);

            if (result == MessageBoxResult.Yes)
            {
                try
                {
                    DownloadButton.IsEnabled = false;
                    string downloadPath = Environment.GetEnvironmentVariable("USERPROFILE") + @"\Downloads\Setup_com0com_v3.0_x64_signed.exe";

                    using (HttpClient client = new HttpClient())
                    {
                        using (HttpResponseMessage response = await client.GetAsync(fileUrl, HttpCompletionOption.ResponseHeadersRead))
                        {
                            response.EnsureSuccessStatusCode();
                            long? totalBytes = response.Content.Headers.ContentLength;
                            using (Stream contentStream = await response.Content.ReadAsStreamAsync())
                            using (FileStream fileStream = new FileStream(downloadPath, FileMode.Create, FileAccess.Write, FileShare.None, 8192, true))
                            {
                                byte[] buffer = new byte[8192];
                                long bytesRead = 0;
                                int bytesReceived;
                                while ((bytesReceived = await contentStream.ReadAsync(buffer, 0, buffer.Length)) > 0)
                                {
                                    await fileStream.WriteAsync(buffer, 0, bytesReceived);
                                    bytesRead += bytesReceived;

                                    if (totalBytes.HasValue)
                                    {
                                        double progress = (double)bytesRead / totalBytes.Value * 100;
                                        DownloadProgress.Value = progress;
                                    }
                                }
                            }
                        }
                    }
                    DownloadProgress.Value = 100;

                    Process.Start(new ProcessStartInfo
                    {
                        FileName = downloadPath,
                        UseShellExecute = true
                    });
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message);
                }
                finally
                {
                    DownloadButton.IsEnabled = true;
                }
            }
        }

        private void Disp_Click(object sender, RoutedEventArgs e)
        {
            string disp = @"C:\Windows\System32\devmgmt.msc";

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = disp,
                    UseShellExecute = true
                });
            }
            catch (System.Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        public bool IsValidComPortName(string portName)
        {
            string pattern = @"^COM\d+$";
            Regex regex = new Regex(pattern, RegexOptions.IgnoreCase);
            return regex.IsMatch(portName);
        }

        private void btnRefresh_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                ((System.Windows.Controls.Button)sender).IsEnabled = false;
                PopulateComPortList();
                ((System.Windows.Controls.Button)sender).IsEnabled = true;
            }
            catch
            {
                ((System.Windows.Controls.Button)sender).IsEnabled = true;
            }
        }

        private void PopulateComPortList()
        {
            cmbComPort.DropDownClosed -= cmbComPort_DropDownClosed;
            cmbComPort2.DropDownClosed -= cmbComPort2_DropDownClosed;

            cmbComPort.Items.Clear();
            cmbComPort2.Items.Clear();
            string[] ports = SerialPort.GetPortNames();
            foreach (string port in ports.OrderBy(p => int.Parse(p.Replace("COM", ""))).ToList())
            {
                if (IsValidComPortName(port))
                {
                    cmbComPort.Items.Add(port);
                    cmbComPort2.Items.Add(port);
                }
            }
            if (cmbComPort.Items.Count > 0)
                cmbComPort.SelectedIndex = 0;
            cmbComPort2.SelectedIndex = 0;
            Status.Text = $"Найдено {cmbComPort.Items.Count + 1} HID устройств";

            cmbComPort.DropDownClosed += cmbComPort_DropDownClosed;
            cmbComPort2.DropDownClosed += cmbComPort2_DropDownClosed;
        }

        private void LoadSavedComPort()
        {
            cmbComPort.DropDownClosed -= cmbComPort_DropDownClosed;
            cmbComPort2.DropDownClosed -= cmbComPort2_DropDownClosed;

            try
            {
                string savedPort = Settings.Default.SavedCom;
                string savedPort2 = Settings.Default.SavedCom2;

                if (!string.IsNullOrEmpty(savedPort) && cmbComPort.Items.Contains(savedPort))
                {
                    cmbComPort.SelectedItem = savedPort;
                }
                else if (cmbComPort.Items.Count > 0)
                {
                    cmbComPort.SelectedIndex = 0;
                }
                if (!string.IsNullOrEmpty(savedPort2) && cmbComPort2.Items.Contains(savedPort2))
                {
                    cmbComPort2.SelectedItem = savedPort2;
                }
                else if (cmbComPort2.Items.Count > 0)
                {
                    cmbComPort2.SelectedIndex = 0;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Не удалось загрузить сохраненный порт " + ex.Message);
            }
            cmbComPort.DropDownClosed += cmbComPort_DropDownClosed;
            cmbComPort2.DropDownClosed += cmbComPort2_DropDownClosed;
        }

        private void btnSave_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (cmbComPort.SelectedItem != null)
                {
                    string selectedOption = cmbComPort.SelectedItem.ToString();

                    if (selectedOption != null)
                    {
                        Settings.Default.SavedCom = selectedOption;
                        Settings.Default.Save();
                        Status.Text = $"Порт {selectedOption} сохранен";
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        private async void cmbComPort_DropDownClosed(object sender, EventArgs e)
        {
            await Task.Delay(100);
            try
            {
                if (cmbComPort.SelectedItem != null)
                {
                    string selectedOption = cmbComPort.SelectedItem.ToString();

                    if (selectedOption != null)
                    {
                        Settings.Default.SavedCom = selectedOption;
                        Settings.Default.Save();
                        Status.Text = $"Сохранено: {selectedOption}";
                        var mainWindow = Application.Current.MainWindow as MainWindow;
                        mainWindow?.UpdateCom(selectedOption);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        private void LoadSavedSetting()
        {
            ScannerComboBox.DropDownClosed -= ScannerComboBox_DropDownClosed;
            MsrComboBox.DropDownClosed -= MsrComboBox_DropDownClosed;
            RfeedComboBox.DropDownClosed -= RfeedComboBox_DropDownClosed;

            try
            {
                string Vid = Settings.Default["ScannerVid"] as string;
                string Pid = Settings.Default["ScannerPid"] as string;
                string ID = Vid + @"/" + Pid;

                string Vid2 = Settings.Default["MsrVid"] as string;
                string Pid2 = Settings.Default["MsrPid"] as string;
                string ID2 = Vid2 + @"/" + Pid2;

                string Vid3 = Settings.Default["RfeedVid"] as string;
                string Pid3 = Settings.Default["RfeedPid"] as string;
                string ID3 = Vid3 + @"/" + Pid3;

                if (!string.IsNullOrEmpty(ID))
                {
                    var selectedDevice = ((List<UsbDeviceInfo>)ScannerComboBox.ItemsSource)
                                         .FirstOrDefault(d => d.DisplayName == ID);

                    if (selectedDevice != null)
                    {
                        ScannerComboBox.SelectedItem = selectedDevice;
                    }
                }

                if (!string.IsNullOrEmpty(ID2))
                {
                    var selectedDevice2 = ((List<UsbDeviceInfo>)MsrComboBox.ItemsSource)
                                         .FirstOrDefault(d => d.DisplayName == ID2);

                    if (selectedDevice2 != null)
                    {
                        MsrComboBox.SelectedItem = selectedDevice2;
                    }
                }

                if (!string.IsNullOrEmpty(ID3))
                {
                    var selectedDevice3 = ((List<UsbDeviceInfo>)RfeedComboBox.ItemsSource)
                                         .FirstOrDefault(d => d.DisplayName == ID3);

                    if (selectedDevice3 != null)
                    {
                        RfeedComboBox.SelectedItem = selectedDevice3;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
            ScannerComboBox.DropDownClosed += ScannerComboBox_DropDownClosed;
            MsrComboBox.DropDownClosed += MsrComboBox_DropDownClosed;
            RfeedComboBox.DropDownClosed += RfeedComboBox_DropDownClosed;
        }

        private void RefreshDeviceList()
        {
            ScannerComboBox.DropDownClosed -= ScannerComboBox_DropDownClosed;
            MsrComboBox.DropDownClosed -= MsrComboBox_DropDownClosed;
            RfeedComboBox.DropDownClosed -= RfeedComboBox_DropDownClosed;

            try
            {
                var devices = GetConnectedUsbHidDevices();
                ScannerComboBox.ItemsSource = devices;
                MsrComboBox.ItemsSource = devices;
                RfeedComboBox.ItemsSource = devices;

                if (devices.Any())
                {
                    ScannerComboBox.SelectedIndex = 0;
                    MsrComboBox.SelectedIndex = 0;
                    RfeedComboBox.SelectedIndex = 0;
                }
                else
                {
                    Status.Text = "USB HID не найдены.";
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }

            ScannerComboBox.DropDownClosed += ScannerComboBox_DropDownClosed;
            MsrComboBox.DropDownClosed += MsrComboBox_DropDownClosed;
            RfeedComboBox.DropDownClosed += RfeedComboBox_DropDownClosed;
        }

        private List<UsbDeviceInfo> GetConnectedUsbHidDevices()
        {
            var devices = new List<UsbDeviceInfo>();
            var uniqueDevices = new HashSet<string>();

            using (var searcher = new ManagementObjectSearcher(
                "SELECT * FROM Win32_PnPEntity WHERE PNPClass = 'HIDClass' AND Name LIKE '%ввод%' OR Name LIKE '%input%'"))
            {
                foreach (var device in searcher.Get())
                {
                    var deviceId = device["DeviceID"]?.ToString();
                    if (string.IsNullOrEmpty(deviceId))
                        continue;

                    var vid = ExtractValue(deviceId, "VID_");
                    var pid = ExtractValue(deviceId, "PID_");

                    if (!string.IsNullOrEmpty(vid) && !string.IsNullOrEmpty(pid))
                    {
                        var deviceKey = $"{vid}_{pid}";

                        if (!uniqueDevices.Contains(deviceKey))
                        {
                            uniqueDevices.Add(deviceKey);

                            devices.Add(new UsbDeviceInfo
                            {
                                VID = vid,
                                PID = pid,
                            });
                        }
                    }
                }
            }

            return devices.OrderBy(d => d.DisplayName).ToList();
        }

        private string ExtractValue(string input, string searchFor)
        {
            try
            {
                var startIndex = input.IndexOf(searchFor, StringComparison.OrdinalIgnoreCase);
                if (startIndex < 0) return null;

                startIndex += searchFor.Length;
                var endIndex = input.IndexOf('&', startIndex);
                if (endIndex < 0) endIndex = input.Length;

                return input.Substring(startIndex, Math.Min(4, endIndex - startIndex));
            }
            catch
            {
                return null;
            }
        }

        private void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            RefreshDeviceList();
        }

        private void RestartButton_Click(object sender, RoutedEventArgs e)
        {
            string applicationPath = Process.GetCurrentProcess().MainModule.FileName;
            Process.Start(applicationPath);
            Application.Current.Shutdown();
        }

        private async void ScannerComboBox_DropDownClosed(object sender, EventArgs e)
        {
            await Task.Delay(100);
            var selectedDevice = ScannerComboBox.SelectedItem as UsbDeviceInfo;
            if (selectedDevice == null)
            {
                MessageBox.Show("Выберите устройство");
                return;
            }
            try
            {
                Settings.Default["ScannerVid"] = selectedDevice.VID;
                Settings.Default["ScannerPid"] = selectedDevice.PID;
                Settings.Default.Save();
                var mainWindow = Application.Current.MainWindow as MainWindow;
                mainWindow?.UpdateFilterScanner(selectedDevice.VID, selectedDevice.PID);

                Status.Text = $"Сохранено: {selectedDevice.DisplayName}";
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        private async void MsrComboBox_DropDownClosed(object sender, EventArgs e)
        {
            await Task.Delay(100);
            var selectedDevice = MsrComboBox.SelectedItem as UsbDeviceInfo;
            if (selectedDevice == null)
            {
                MessageBox.Show("Выберите устройство");
                return;
            }
            try
            {
                Settings.Default["MsrVid"] = selectedDevice.VID;
                Settings.Default["MsrPid"] = selectedDevice.PID;
                Settings.Default.Save();
                var mainWindow = Application.Current.MainWindow as MainWindow;
                mainWindow?.UpdateFilterMsr(selectedDevice.VID, selectedDevice.PID);

                Status.Text = $"Сохранено: {selectedDevice.DisplayName}";
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        private async void RfeedComboBox_DropDownClosed(object sender, EventArgs e)
        {
            await Task.Delay(100);
            var selectedDevice = RfeedComboBox.SelectedItem as UsbDeviceInfo;
            if (selectedDevice == null)
            {
                MessageBox.Show("Выберите устройство");
                return;
            }
            try
            {
                Settings.Default["RfeedVid"] = selectedDevice.VID;
                Settings.Default["RfeedPid"] = selectedDevice.PID;
                Settings.Default.Save();
                var mainWindow = Application.Current.MainWindow as MainWindow;
                mainWindow?.UpdateFilterRfeed(selectedDevice.VID, selectedDevice.PID);

                Status.Text = $"Сохранено: {selectedDevice.DisplayName}";
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        private async void cmbComPort2_DropDownClosed(object sender, EventArgs e)
        {
            await Task.Delay(100);
            try
            {
                if (cmbComPort2.SelectedItem != null)
                {
                    string selectedOption2 = cmbComPort2.SelectedItem.ToString();

                    if (selectedOption2 != null)
                    {
                        Settings.Default.SavedCom2 = selectedOption2;
                        Settings.Default.Save();
                        Status.Text = $"Сохранено: {selectedOption2}";
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        public static string BytesToAsciiString(byte[] bytes)
        {
            ASCIIEncoding ascii = new ASCIIEncoding();
            string asciiString = ascii.GetString(bytes);
            return asciiString;
        }

        public static string ConvertBytesToString(byte[] bytes)
        {
            StringBuilder sb = new StringBuilder();

            foreach (byte b in bytes)
            {
                if (b >= 32 && b <= 126)
                {
                    sb.Append(Encoding.ASCII.GetString(new byte[] { b }));
                }
                else
                {
                    sb.Append($"[{b.ToString("X2")}]");
                }
            }
            return sb.ToString();
        }

        private void SerialPort_DataReceived(object sender, SerialDataReceivedEventArgs e)
        {
            int bytesToRead = _serialPort.BytesToRead;
            byte[] buffer = new byte[bytesToRead];
            _serialPort.Read(buffer, 0, bytesToRead);
            _serialPort.DiscardInBuffer();
            StringBuilder hexString = new StringBuilder();
            foreach (byte b in buffer)
            {
                hexString.AppendFormat("{0:X2} ", b);
            }

            byte[] myBytes = buffer;
            string result = BytesToAsciiString(myBytes);
            string result2 = ConvertBytesToString(myBytes);
            Dispatcher.Invoke(() =>
            {
                txtReceivedData.Clear();
                txtReceivedData.AppendText(result2 + "\n");
            });
        }

        private void btnOpen_Click(object sender, RoutedEventArgs e)
        {
            if (cmbComPort2.SelectedItem == null)
            {
                MessageBox.Show("Выберите порт.");
                return;
            }

            _serialPort = new SerialPort(cmbComPort2.SelectedItem.ToString());
            _serialPort.BaudRate = int.Parse((cmbBaudRate2.SelectedItem as ComboBoxItem).Content.ToString());
            _serialPort.ReadTimeout = 500;
            _serialPort.DataReceived += SerialPort_DataReceived;

            try
            {
                _serialPort.Open();
                _serialPort.DiscardInBuffer();
                btnOpenPort.IsEnabled = false;
                btnClosePort.IsEnabled = true;
                Status.Text = $"Подключено к {_serialPort.PortName}";
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }

        private void btnClose_Click(object sender, RoutedEventArgs e)
        {
            if (_serialPort != null && _serialPort.IsOpen)
            {
                try
                {
                    btnOpenPort.IsEnabled = true;
                    btnClosePort.IsEnabled = false;
                    _serialPort.Close();
                    _serialPort.Dispose();
                    Status.Text = $"Отключено от {_serialPort.PortName}";
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message);
                }
            }
        }

        private void Hid2Com_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            btnClose_Click(btnClosePort, new RoutedEventArgs());
        }
    }
}




















using BarcodeScanner;
using BarcodeScanner.Properties;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;
using Application = System.Windows.Application;
using MessageBox = System.Windows.MessageBox;

namespace BarcodeScannerApp
{
    public static class LayoutConverter
    {
        private static readonly Dictionary<char, char> RussianToEnglishMap = new Dictionary<char, char>
        {
            {'й', 'q'}, {'ц', 'w'}, {'у', 'e'}, {'к', 'r'}, {'е', 't'}, {'н', 'y'}, {'г', 'u'}, {'ш', 'i'}, {'щ', 'o'}, {'з', 'p'}, {'х', '['}, {'ъ', ']'},
            {'ф', 'a'}, {'ы', 's'}, {'в', 'd'}, {'а', 'f'}, {'п', 'g'}, {'р', 'h'}, {'о', 'j'}, {'л', 'k'}, {'д', 'l'}, {'ж', ';'}, {'э', '\''},
            {'я', 'z'}, {'ч', 'x'}, {'с', 'c'}, {'м', 'v'}, {'и', 'b'}, {'т', 'n'}, {'ь', 'm'}, {'б', ','}, {'ю', '.'},
            {'Й', 'Q'}, {'Ц', 'W'}, {'У', 'E'}, {'К', 'R'}, {'Е', 'T'}, {'Н', 'Y'}, {'Г', 'U'}, {'Ш', 'I'}, {'Щ', 'O'}, {'З', 'P'}, {'Х', '{'}, {'Ъ', '}'},
            {'Ф', 'A'}, {'Ы', 'S'}, {'В', 'D'}, {'А', 'F'}, {'П', 'G'}, {'Р', 'H'}, {'О', 'J'}, {'Л', 'K'}, {'Д', 'L'}, {'Ж', ':'}, {'Э', '"'},
            {'Я', 'Z'}, {'Ч', 'X'}, {'С', 'C'}, {'М', 'V'}, {'И', 'B'}, {'Т', 'N'}, {'Ь', 'M'}, {'Б', '<'}, {'Ю', '>'}, {'ё', '`'}, {'Ё', '~'}
        };

        public static string ConvertRussianToEnglishLayout(string input)
        {
            if (string.IsNullOrEmpty(input))
                return input;

            char[] result = new char[input.Length];

            for (int i = 0; i < input.Length; i++)
            {
                if (RussianToEnglishMap.TryGetValue(input[i], out char englishChar))
                {
                    result[i] = englishChar;
                }
                else
                {
                    result[i] = input[i];
                }
            }

            return new string(result);
        }
    }

    public class AsciiConverter
    {
        public static string StringToAscii2Digits(string inputString)
        {
            if (string.IsNullOrEmpty(inputString))
            {
                return string.Empty;
            }

            StringBuilder hexBuilder = new StringBuilder();
            foreach (char c in inputString)
            {
                byte asciiByte = (byte)c;
                hexBuilder.AppendFormat("{0:X2} ", asciiByte);
            }

            if (hexBuilder.Length > 0)
            {
                hexBuilder.Length--;
            }

            return hexBuilder.ToString();
        }
    }

    public static class DailyLogger
    {
        private static string _logDirectory = "Logs";
        private static string _logFileNamePrefix = "Log-";

        public static void LogMessage(string message)
        {
            string fullLogDirectoryPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, _logDirectory);
            if (!Directory.Exists(fullLogDirectoryPath))
            {
                Directory.CreateDirectory(fullLogDirectoryPath);
            }

            string dailyLogFileName = $"{_logFileNamePrefix}{DateTime.Now:yyyy-MM-dd}.txt";
            string fullLogFilePath = Path.Combine(fullLogDirectoryPath, dailyLogFileName);

            try
            {
                System.IO.File.AppendAllText(fullLogFilePath, $"{DateTime.Now:HH:mm:ss} {message}{Environment.NewLine}");
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }
    }

    public class StringProcessor
    {
        public static byte[] ProcessInput(string input)
        {
            if (input.Length > 33)
                return null;

            if (input.Length < 18 ||
                !input.StartsWith("01") ||
                !input.Substring(2, 14).All(char.IsDigit) ||
                !input.Substring(16, 2).Equals("21"))
                return null;

            string restPart = input.Substring(18);
            if (!restPart.Contains("93"))
                return null;

            byte[] inputBytes = Encoding.ASCII.GetBytes(input);

            int indexOf93 = restPart.IndexOf("93");
            int fullIndex = 18 + indexOf93;

            byte[] resultBytes = new byte[inputBytes.Length + 2];

            Array.Copy(inputBytes, 0, resultBytes, 0, fullIndex);

            resultBytes[fullIndex] = 29;

            Array.Copy(inputBytes, fullIndex, resultBytes, fullIndex + 1, inputBytes.Length - fullIndex);

            resultBytes[resultBytes.Length - 1] = 13;

            return resultBytes;
        }

        public static string ProcessInputHex(string input)
        {
            byte[] result = ProcessInput(input);
            return result != null ? BitConverter.ToString(result) : "Invalid input";
        }
    }

    public partial class MainWindow : System.Windows.Window
    {
        string SavedCom = Settings.Default.SavedCom;
        bool SavedLog = Settings.Default.EnableLogging;
        bool SavedFilter = Settings.Default.EnableFilter;
        long ThresholdMilliseconds = 100;

        private NotifyIcon notifyIcon;
        private bool isExiting = false;
        private const int WM_INPUT = 0x00FF;
        private IntPtr _deviceHandle = IntPtr.Zero;
        private bool _isListening = false;
        private SerialPort _serialPort;
        private HttpClient httpClient;
        private Stopwatch stopwatch = new Stopwatch();
        private Stopwatch stopwatch2 = new Stopwatch();

        string TARGET_VID = Settings.Default.ScannerVid;
        string TARGET_PID = Settings.Default.ScannerPid;
        string TARGET_VID2 = Settings.Default.MsrVid;
        string TARGET_PID2 = Settings.Default.MsrPid;
        string TARGET_VID3 = Settings.Default.RfeedVid;
        string TARGET_PID3 = Settings.Default.RfeedPid;

        private const uint RIDI_DEVICEINFO = 0x2000000b;
        private const uint RIDI_DEVICENAME = 0x20000007;

        public MainWindow()
        {
            InitializeComponent();

            Loaded += MainWindow_Loaded;
            Closing += MainWindow_Closing;
            InitializeSystemTray();
            MakeWindowInvisible();
        }

        public void UpdateCom(string newValue)
        {
            SavedCom = newValue;
            Log($"Значение порт изменено на: {newValue}");
        }

        public void UpdateFilterScanner(string hid, string pid)
        {
            TARGET_VID = hid;
            TARGET_PID = pid;
            Log($"Значение ID Scanner изменено на: {hid}/{pid} ");
        }

        public void UpdateFilterMsr(string hid, string pid)
        {
            TARGET_VID2 = hid;
            TARGET_PID2 = pid;
            Log($"Значение ID Msr изменено на: {hid}/{pid} ");
        }

        public void UpdateFilterRfeed(string hid, string pid)
        {
            TARGET_VID3 = hid;
            TARGET_PID3 = pid;
            Log($"Значение ID Rfeed изменено на: {hid}/{pid} ");
        }

        public void UpdateFilterCheck(bool newValue)
        {
            SavedFilter = newValue;
            Log($"Значение использовать фильтр по ID изменено на: {newValue} ");
        }

        public void UpdateLog(bool newValue)
        {
            SavedLog = newValue;
            Log($"Значение вести логирование изменено на: {newValue} ");
        }

        private void MakeWindowInvisible()
        {
            this.Opacity = 0;
            this.ShowInTaskbar = false;
            this.WindowStyle = WindowStyle.None;
            this.AllowsTransparency = true;
        }

        private void InitializeSystemTray()
        {
            notifyIcon = new NotifyIcon();
            notifyIcon.Icon = SystemIcons.Application;
            notifyIcon.Text = "Hid2Com";
            notifyIcon.ContextMenuStrip = CreateContextMenu();
            notifyIcon.DoubleClick += (s, e) => ShowHid2Com();
            notifyIcon.Visible = true;
            HideToSystemTray();
        }

        private ContextMenuStrip CreateContextMenu()
        {
            var contextMenu = new ContextMenuStrip();
            contextMenu.ShowImageMargin = false;

            var showItem = new ToolStripMenuItem("  Настройки");
            showItem.Click += (s, e) => ShowHid2Com();
            contextMenu.Items.Add(showItem);

            var exitItem = new ToolStripMenuItem("  Выход");
            exitItem.Click += (s, e) => ExitApplication();
            contextMenu.Items.Add(exitItem);

            return contextMenu;
        }

        private void ShowHid2Com()
        {
            Window existingWindow = Application.Current.Windows.OfType<Hid2Com>().FirstOrDefault();

            if (existingWindow == null)
            {
                System.Drawing.Point cursorPos = System.Windows.Forms.Cursor.Position;
                Hid2Com childWindow = new Hid2Com();
                System.Drawing.Rectangle workingArea = Screen.PrimaryScreen.WorkingArea;

                double left = workingArea.Right - childWindow.Width;
                double top = workingArea.Bottom - childWindow.Height;

                childWindow.Left = left;
                childWindow.Top = top;
                childWindow.Show();
                WindowState = WindowState.Normal;
                ShowInTaskbar = false;
                Activate();
            }
        }

        private void HideToSystemTray()
        {
            ShowInTaskbar = false;
        }

        private void ExitApplication()
        {
            isExiting = true;
            notifyIcon?.Dispose();
            Application.Current.Shutdown();
        }

        protected override void OnStateChanged(EventArgs e)
        {
            if (WindowState == WindowState.Minimized)
            {
                HideToSystemTray();
            }

            base.OnStateChanged(e);
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (!isExiting)
            {
                e.Cancel = true;
                HideToSystemTray();
                return;
            }

            base.OnClosing(e);
        }

        protected override void OnClosed(EventArgs e)
        {
            notifyIcon?.Dispose();
            base.OnClosed(e);
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            StartHidListening();
            RefreshDevices();
            string targetProcessName = "BarcodeScanner";

            Process[] processes = Process.GetProcessesByName(targetProcessName);

            if (processes.Length > 1)
            {
                Application.Current.Shutdown();
            }
        }

        private void MainWindow_Closing(object sender, CancelEventArgs e)
        {
            StopHidListening();
        }

        private void StartHidListening()
        {
            if (_isListening) return;

            var windowHelper = new WindowInteropHelper(this);
            windowHelper.EnsureHandle();
            HwndSource source = HwndSource.FromHwnd(windowHelper.Handle);
            source.AddHook(HidMessageHandler);

            RAWINPUTDEVICE[] rid = new RAWINPUTDEVICE[1];

            rid[0].usUsagePage = 0x01;
            rid[0].usUsage = 0x06;
            rid[0].dwFlags = 0x00000100;
            rid[0].hwndTarget = windowHelper.Handle;

            if (!RegisterRawInputDevices(rid, (uint)rid.Length, (uint)Marshal.SizeOf(rid[0])))
            {
                Log("Не удалось зарегистрировать устройство HID.");
            }
            else
            {
                _isListening = true;
                Log("Начато прослушивание HID устройств.");
            }
        }

        private void StopHidListening()
        {
            try
            {
                if (!_isListening) return;

                var windowHelper = new WindowInteropHelper(this);
                RAWINPUTDEVICE[] rid = new RAWINPUTDEVICE[1];

                rid[0].usUsagePage = 0x01;
                rid[0].usUsage = 0x06;
                rid[0].dwFlags = 0x00000100;
                rid[0].hwndTarget = IntPtr.Zero;

                RegisterRawInputDevices(rid, (uint)rid.Length, (uint)Marshal.SizeOf(rid[0]));
                _isListening = false;
                Log("Прослушивание HID устройств остановлено.");
            }
            catch (Exception ex)
            {
            }
        }

        private IntPtr HidMessageHandler(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_INPUT)
            {
                ProcessRawInput(lParam);
                handled = true;
            }
            return IntPtr.Zero;
        }

        private bool IsTargetDevice(IntPtr hDevice)
        {
            if (SavedFilter)
            {
                uint nameSize = 0;

                if (GetRawInputDeviceInfo(hDevice, RIDI_DEVICENAME, IntPtr.Zero, ref nameSize) == unchecked((uint)-1))
                {
                    return false;
                }

                IntPtr pName = Marshal.AllocHGlobal((int)nameSize);
                try
                {
                    if (GetRawInputDeviceInfo(hDevice, RIDI_DEVICENAME, pName, ref nameSize) == unchecked((uint)-1))
                    {
                        return false;
                    }

                    string deviceName = Marshal.PtrToStringAnsi(pName);

                    return (deviceName.Contains($"VID_{TARGET_VID}") && deviceName.Contains($"PID_{TARGET_PID}"))
                        || (deviceName.Contains($"VID_{TARGET_VID2}") && deviceName.Contains($"PID_{TARGET_PID2}"))
                        || (deviceName.Contains($"VID_{TARGET_VID3}") && deviceName.Contains($"PID_{TARGET_PID3}"));
                }
                finally
                {
                    Marshal.FreeHGlobal(pName);
                }
            }
            else { return true; }
        }

        private void ProcessRawInput(IntPtr hInput)
        {
            uint dwSize = 0;

            GetRawInputData(hInput, 0x10000003, IntPtr.Zero, ref dwSize, (uint)Marshal.SizeOf(typeof(RAWINPUTHEADER)));

            if (dwSize == 0) return;

            byte[] buffer = new byte[dwSize];

            if (GetRawInputData(hInput, 0x10000003, Marshal.UnsafeAddrOfPinnedArrayElement(buffer, 0),
                ref dwSize, (uint)Marshal.SizeOf(typeof(RAWINPUTHEADER))) == dwSize)
            {
                RAWINPUT raw = RawDataToStructure<RAWINPUT>(buffer);
                if (IsTargetDevice(raw.header.hDevice))
                {
                    if (raw.header.dwType == 1)
                    {
                        ProcessKeyboardInput(raw);
                    }
                }
            }
        }

        private StringBuilder _currentScan = new StringBuilder();

        static byte[] CheckStringInput(string input)
        {
            if (Regex.IsMatch(input, @"^\d{10}$"))
            {
                string result = "ypos://c/" + input;
                byte[] bytes2 = Encoding.ASCII.GetBytes(result);
                byte[] crlf = { 0x0D, 0x0A };
                byte[] bytes = bytes2.Concat(crlf).ToArray();

                return bytes;
            }

            if (Regex.IsMatch(input, @"^\d{16}\D\d{17}$") && input.Length == 34)
            {
                string result = "ypos://c/" + input.Substring(0, 16);
                byte[] bytes2 = Encoding.ASCII.GetBytes(result);
                byte[] crlf = { 0x0D, 0x0A };
                byte[] bytes = bytes2.Concat(crlf).ToArray();
                return bytes;
            }

            if (input.Length <= 33 &&
                input.Length >= 18 &&
                Regex.IsMatch(input, @"^01\d{14}21") &&
                input.Substring(18).Contains("93"))
            {
                string result = LayoutConverter.ConvertRussianToEnglishLayout(input);
                byte[] bytes2 = StringProcessor.ProcessInput(result);
                byte[] crlf = { 0x0A };
                byte[] bytes = bytes2.Concat(crlf).ToArray();
                return bytes;
            }

            return null;
        }

        static string CheckStringInput2(string input)
        {
            if (Regex.IsMatch(input, @"^\d{10}$"))
            {
                string result = "ypos://c/" + input;
                return result;
            }

            if (Regex.IsMatch(input, @"^\d{16}\D\d{17}$") && input.Length == 34)
            {
                string result = "ypos://c/" + input.Substring(0, 16);
                return result;
            }

            if (input.Length <= 33 &&
                input.Length >= 18 &&
                Regex.IsMatch(input, @"^01\d{14}21") &&
                input.Substring(18).Contains("93"))
            {
                string result = LayoutConverter.ConvertRussianToEnglishLayout(input);
                return result;
            }

            return null;
        }

        private void ProcessKeyboardInput(RAWINPUT raw)
        {
            var keyboard = raw.data.keyboard;
            long elapsedMs = stopwatch.ElapsedMilliseconds;

            if (keyboard.Message == 0x0100)
            {
                if (!stopwatch.IsRunning)
                {
                    stopwatch.Start();
                }

                byte[] inputBuffer = new byte[] { (byte)keyboard.VKey };
                string rawHex = BitConverter.ToString(inputBuffer);

                byte[] keyboardState = new byte[256];
                GetKeyboardState(keyboardState);

                uint scanCode = MapVirtualKey(keyboard.VKey, 0);
                StringBuilder stringBuilder = new StringBuilder(10);

                int result = ToUnicode(keyboard.VKey, scanCode, keyboardState, stringBuilder,
                    stringBuilder.Capacity, 0);

                if (result > 0)
                {
                    char scannedChar = stringBuilder[0];

                    if (keyboard.VKey == 0x0D)
                    {
                        string finalBarcodeRaw = _currentScan.ToString();
                        string tranformedText = CheckStringInput2(finalBarcodeRaw);
                        if (CheckStringInput(finalBarcodeRaw) != null)
                        {
                            try
                            {
                                byte[] data = CheckStringInput(finalBarcodeRaw);
                                string selectedComport = SavedCom;
                                int selectedBaudRate = 9600;

                                using (SerialPort _serialPort = new SerialPort(selectedComport))
                                {
                                    _serialPort.BaudRate = selectedBaudRate;
                                    _serialPort.Parity = Parity.None;
                                    _serialPort.StopBits = StopBits.One;
                                    _serialPort.DataBits = 8;
                                    _serialPort.Handshake = Handshake.None;
                                    _serialPort.WriteTimeout = 500;

                                    try
                                    {
                                        _serialPort.Open();
                                        if (_serialPort.IsOpen)
                                        {
                                            Log(@"Порт " + selectedComport + @" успешно открыт");
                                            _serialPort.Write(data, 0, data.Length);
                                            _serialPort.DiscardOutBuffer();

                                            Log($"Передано: {tranformedText}");
                                            _serialPort.Close();

                                            Log(@"Порт " + selectedComport + @" успешно закрыт");
                                        }
                                    }
                                    catch (Exception ex)
                                    {
                                        Log($"{ex.Message} Проверьте, открыт ли второй порт!");
                                    }
                                }
                            }
                            catch (Exception ex)
                            {
                                Log($"{ex.Message}");
                            }
                            _currentScan.Clear();
                            stopwatch.Stop();
                            stopwatch.Reset();
                        }
                        else
                        {
                            Log($"'{finalBarcodeRaw}' не соответствует условиям!");
                            _currentScan.Clear();
                            stopwatch.Stop();
                            stopwatch.Reset();
                        }
                        stopwatch.Stop();
                        stopwatch.Reset();
                    }
                    else if (elapsedMs > ThresholdMilliseconds)
                    {
                        _currentScan.Clear().Append(scannedChar);
                        Log($"Превышено 100 мс. между вводом символов.Сброс буфера!");
                        stopwatch.Restart();
                    }
                    else if (char.IsLetterOrDigit(scannedChar) || char.IsPunctuation(scannedChar) ||
                          char.IsSymbol(scannedChar) || scannedChar == ' ')
                    {
                        _currentScan.Append(scannedChar);
                        stopwatch.Restart();
                    }
                }
            }
        }

        private void RefreshDevices()
        {
            try
            {
                uint deviceCount = 0;
                uint dwSize = (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICELIST));

                if (GetRawInputDeviceList(IntPtr.Zero, ref deviceCount, dwSize) == 0)
                {
                    RAWINPUTDEVICELIST[] deviceList = new RAWINPUTDEVICELIST[deviceCount];

                    if (GetRawInputDeviceList(Marshal.UnsafeAddrOfPinnedArrayElement(deviceList, 0),
                        ref deviceCount, dwSize) == deviceCount)
                    {
                        int hidDeviceCount = 0;
                        foreach (var device in deviceList)
                        {
                            if (device.dwType == 0)
                            {
                                hidDeviceCount++;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log($"Ошибка: {ex.Message}");
            }
        }

        private void Log(string message)
        {
            try
            {
                DailyLogger.LogMessage(message);
            }
            catch
            {
            }
        }

        private T RawDataToStructure<T>(byte[] rawData) where T : struct
        {
            GCHandle handle = GCHandle.Alloc(rawData, GCHandleType.Pinned);
            try
            {
                return (T)Marshal.PtrToStructure(handle.AddrOfPinnedObject(), typeof(T));
            }
            finally
            {
                handle.Free();
            }
        }

        [DllImport("user32.dll")]
        private static extern uint GetRawInputDeviceList(IntPtr pRawInputDeviceList,
            ref uint uiNumDevices, uint cbSize);

        [DllImport("user32.dll")]
        private static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] pRawInputDevices,
            uint uiNumDevices, uint cbSize);

        [DllImport("user32.dll")]
        private static extern uint GetRawInputData(IntPtr hRawInput, uint uiCommand,
            IntPtr pData, ref uint pcbSize, uint cbSizeHeader);

        [DllImport("user32.dll")]
        private static extern bool GetKeyboardState(byte[] lpKeyState);

        [DllImport("user32.dll")]
        private static extern int ToUnicode(uint wVirtKey, uint wScanCode, byte[] lpKeyState,
            [Out, MarshalAs(UnmanagedType.LPWStr, SizeConst = 64)] StringBuilder pwszBuff,
            int cchBuff, uint wFlags);

        [DllImport("user32.dll")]
        private static extern uint MapVirtualKey(uint uCode, uint uMapType);

        [StructLayout(LayoutKind.Sequential)]
        internal struct RAWINPUTDEVICE
        {
            public ushort usUsagePage;
            public ushort usUsage;
            public uint dwFlags;
            public IntPtr hwndTarget;
        }

        [DllImport("user32.dll")]
        private static extern uint GetRawInputDeviceInfo(IntPtr hDevice, uint uiCommand,
                                                IntPtr pData, ref uint pcbSize);

        [StructLayout(LayoutKind.Sequential)]
        internal struct RAWINPUTDEVICELIST
        {
            public IntPtr hDevice;
            public uint dwType;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct RAWINPUTHEADER
        {
            public uint dwType;
            public uint dwSize;
            public IntPtr hDevice;
            public IntPtr wParam;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct RAWKEYBOARD
        {
            public ushort MakeCode;
            public ushort Flags;
            public ushort Reserved;
            public ushort VKey;
            public uint Message;
            public ulong ExtraInformation;
        }

        [StructLayout(LayoutKind.Explicit)]
        internal struct RAWINPUTDATA
        {
            [FieldOffset(0)]
            public RAWKEYBOARD keyboard;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct RAWINPUT
        {
            public RAWINPUTHEADER header;
            public RAWINPUTDATA data;
        }
    }
}