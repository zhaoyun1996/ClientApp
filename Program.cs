using Fleck;
using Microsoft.Win32;
using MISA.ASP.ClientApp.Config;
using MISA.ASP.ClientApp.UI.MessageBox;
using MISA.ASP.ClientApp.Utils.Logging;
using MISA.ASP.ClientApp.Utils.UriHandler;
using Newtonsoft.Json;
using System;
using System.Configuration;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Windows.Forms;

namespace MISA.ASP.ClientApp
{
    static class Program
    {
        /// <summary>
        /// Gets the main form in the application.
        /// </summary>
        internal static frmAboutUs MainForm { get; private set; }
        internal static bool InProcessing { get; set; } = false;
        internal static string LatestDownloadLink { get; set; }
        internal static ToolConfig ToolConfig { get; set; }
        internal static bool SocketRunning { get; set; } = false;
        internal static IWebSocketConnection CurrentWebSocketConnection { get; set; }

        /// <summary>
        /// The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            ServicePointManager.Expect100Continue = true;
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Ssl3 | SecurityProtocolType.Tls | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls12;

            // Bo sung them canh bao loi neu thieu file cau hinh
            var toolVersion = ConfigurationManager.AppSettings["Version"];
            if (string.IsNullOrEmpty(toolVersion))
            {
                new frmError("Cau hinh khong hop le. Vui long tai va cai dat lai tien ich dong bo").ShowDialog();
                return;
            }

            if (ConfigurationManager.AppSettings["Env"] == "Dev")
            {
                var applicationPath = $@"{Path.Combine(AppDomain.CurrentDomain.BaseDirectory, AppDomain.CurrentDomain.RelativeSearchPath ?? "")}\MISA.ASP.ClientApp.exe";
                var KeyTest = Registry.CurrentUser.OpenSubKey("Software", true).OpenSubKey("Classes", true);
                RegistryKey key = KeyTest.CreateSubKey("MisaASPLauncherDev");
                key.SetValue("URL Protocol", "MisaASPLauncherDev");
                key.CreateSubKey(@"shell\open\command").SetValue("", "\"" + applicationPath + "\" \"%1\"");
            }

            ToolConfig = new ToolConfig();
            StartWebSocketServer();

            Uri uri = null;
            if (args != null && args.Length > 0)
            {
                // a URI was passed and needs to be handled
                try
                {
                    uri = new Uri(args[0].Trim());
                }
                catch (UriFormatException)
                {
                    Console.WriteLine("Invalid URI.");
                }
            }

            IUriHandler handler = UriHandler.GetHandler();
            if (handler != null)
            {
                handler.HandleUri(uri);

                StartWebSocketServer();
            }
            else
            {
                // this must become the singular instance of the application
                UriHandler.Register();

                MainForm = new frmAboutUs();

                if (uri != null)
                {
                    // a URI was passed, handle it locally
                    MainForm.Shown += (o, e) =>
                    {
                        new UriHandler().HandleUri(uri);
                        StartWebSocketServer();
                    };
                }

                // load and display the main form
                Application.Run(MainForm);
            }
        }

        /// <summary>
        /// Viet ma xac thuc chung chi may chu o day
        /// Tra ve true neu chung chi hop le, nguoc lai tra ve false
        /// Vi du: 
        /// return certificate.Subject.Contains("YourServerDomain.com");
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="certificate"></param>
        /// <param name="chain"></param>
        /// <param name="sslPolicyErrors"></param>
        /// <returns></returns>
        static bool ValidateServerCertificate(object sender, X509Certificate certificate, X509Chain chain, SslPolicyErrors sslPolicyErrors)
        {
            string expectedServerDomain = null;
            return string.IsNullOrEmpty(expectedServerDomain) || certificate.Subject.Contains(expectedServerDomain);
        }

        /// <summary>
        /// Chay socket local
        /// </summary>
        private static void StartWebSocketServer()
        {
            // neu socket dang chay thi khong chay lai
            if (SocketRunning)
            {
                return;
            }

            // Setup callback vertify certificate server.
            ServicePointManager.ServerCertificateValidationCallback = ValidateServerCertificate;
            var server = new WebSocketServer("ws://0.0.0.0:12308")
            {
                RestartAfterListenError = true
            };

            if (server.ListenerSocket != null)
            {
                server.ListenerSocket.NoDelay = true;
            }

            server.EnabledSslProtocols = SslProtocols.Ssl3 | SslProtocols.Tls | SslProtocols.Tls11 | SslProtocols.Tls12;

            try
            {
                // Initialize and start WebSocket Service.
                server.Start(socket =>
                {
                    socket.OnOpen = () =>
                    {
                        CurrentWebSocketConnection = socket;
                        SocketRunning = true;
                        LogUtil.LogInfo("MISA ASP SOCKET RUNNING AT PORT 12308");
                    };
                    socket.OnClose = () =>
                    {
                        CurrentWebSocketConnection = null;
                        SocketRunning = false;
                    };
                    socket.OnMessage = (message) =>
                    {
                        new UriHandler().HandleReceiveWebSocket(message, socket);
                    };
                    socket.OnError = ex =>
                    {
                        LogUtil.LogError($"WebSocketServer Error {JsonConvert.SerializeObject(ex)}");
                    };
                });
            }
            catch (Exception ex)
            {
                LogUtil.LogError($"Failed to start WebSocket server: {ex.Message}");
                throw;
            }
        }
    }
}
