using CountersPlus.Counters.Custom;
using CountersPlus.Utils;
using System;
using System.Diagnostics;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using Zenject;

namespace HypeRateCounterMod
{
    public class HypeRateCounter : BasicCustomCounter
    {
        private TMP_Text _textMesh;
        private ClientWebSocket _webSocket;
        private CancellationTokenSource _cancellationTokenSource;

        // ⚠️ Remplacez cette chaîne par votre propre ID de session HypeRate
        private readonly string _sessionID = "VOTRE_ID_DE_SESSION_HYPERATE";

        public override void CounterInit()
        {
            // 1. Crée le texte textuel en utilisant les réglages de positionnement de Counters+
            _textMesh = CanvasUtility.CreateTextFromSettings(Settings);
            _textMesh.text = "HR: --";
            _textMesh.fontSize = 4;
            _textMesh.alignment = TextAlignmentOptions.Center;

            // 2. Initialisation de la connexion WebSocket vers HypeRate
            _cancellationTokenSource = new CancellationTokenSource();
            _ = ConnectToHypeRateAsync(_cancellationTokenSource.Token);
        }

        public override void CounterDestroy()
        {
            // Nettoyage des tâches et fermeture propre du WebSocket lors de la fin du niveau
            _cancellationTokenSource?.Cancel();
            if (_webSocket != null && _webSocket.State == WebSocketState.Open)
            {
                try
                {
                    _webSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closing", CancellationToken.None);
                    _webSocket.Dispose();
                }
                catch { }
            }
        }

        private async Task ConnectToHypeRateAsync(CancellationToken cancellationToken)
        {
            _webSocket = new ClientWebSocket();
            try
            {
                Uri uri = new Uri("wss://ws.hyperate.io/socket/websocket");
                await _webSocket.ConnectAsync(uri, cancellationToken);

                // Message d'adhésion au canal de session HypeRate (Protocole Phoenix Channels)
                string joinMessage = $"{{\"topic\": \"room_{_sessionID}\", \"event\": \"phx_join\", \"payload\": {{}}, \"ref\": \"0\"}}";
                byte[] bytes = Encoding.UTF8.GetBytes(joinMessage);
                await _webSocket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, cancellationToken);

                byte[] buffer = new byte[1024];
                while (_webSocket.State == WebSocketState.Open && !cancellationToken.IsCancellationRequested)
                {
                    WebSocketReceiveResult result = await _webSocket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken);
                    if (result.MessageType == WebSocketMessageType.Text)
                    {
                        string message = Encoding.UTF8.GetString(buffer, 0, result.Count);

                        // Analyse basique du message pour extraire la valeur "hr"
                        if (message.Contains("hr"))
                        {
                            int hrIndex = message.IndexOf("\"hr\":");
                            if (hrIndex != -1)
                            {
                                int startIndex = hrIndex + 5;
                                int endIndex = message.IndexOfAny(new char[] { ',', '}' }, startIndex);
                                if (endIndex != -1)
                                {
                                    string hrStr = message.Substring(startIndex, endIndex - startIndex).Trim();
                                    if (int.TryParse(hrStr, out int hr))
                                    {
                                        // Modification de l'UI Unity (Doit s'exécuter sur le thread principal si nécessaire)
                                        // Sur certaines versions de Beat Saber, les maj d'UI directes depuis un WS threadé nécessitent un Dispatcher, 
                                        // mais Unity gère souvent l'assignation de texte simple de manière tolérante.
                                        if (_textMesh != null)
                                        {
                                            // Utilisation d'un appel direct ou via un Dispatcher Unity si l'affichage saute
                                            _textMesh.text = $"HR: {hr} BPM";
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogError($"[HypeRateCounter] Erreur de connexion WebSocket: {ex.Message}");
            }
        }
    }
}