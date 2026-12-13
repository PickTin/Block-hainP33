
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using BlockChainP33.Models;

namespace BlockChainP33.Services
{
    public class P2pService
    {
        private readonly BlockChain _blockChain;
        private readonly Mempool _mempool;
        private readonly TcpListener _listener;
        private readonly JsonSerializerOptions _jsonOptions;

        private readonly List<(string ip, int port)> _peers =
            new List<(string ip, int port)>();

        private readonly object _peersLock = new object();

        private volatile bool _isListening;

        public P2pService(BlockChain blockChain, int port, Mempool mempool)
        {
            _blockChain = blockChain ??
                throw new ArgumentNullException(nameof(blockChain));

            _mempool = mempool ??
                throw new ArgumentNullException(nameof(mempool));

            _listener = new TcpListener(IPAddress.Any, port);

            _jsonOptions = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            };
        }

        public void AddPeer(string ip, int port)
        {
            if (string.IsNullOrWhiteSpace(ip))
                throw new ArgumentException("Peer IP cannot be empty.");

            if (port < 1 || port > 65535)
                throw new ArgumentException("Invalid peer port.");

            lock (_peersLock)
            {
                if (!_peers.Contains((ip, port)))
                    _peers.Add((ip, port));
            }
        }

        public void StartListening()
        {
            if (_isListening)
                return;

            _listener.Start();
            _isListening = true;

            _ = Task.Run(ListenAsync);

            Console.WriteLine("P2P listener started.");
        }

        public void StopListening()
        {
            if (!_isListening)
                return;

            _isListening = false;
            _listener.Stop();

            Console.WriteLine("P2P listener stopped.");
        }

        public async Task SendMessageAsync<T>(
            string type,
            T data,
            string ipAddress,
            int port)
        {
            var message = new NetworkMessage
            {
                Type = type,
                Data = JsonSerializer.SerializeToElement(data)
            };

            var jsonData = JsonSerializer.Serialize(message);
            var bytesToSend = Encoding.UTF8.GetBytes(jsonData);

            using (var client = new TcpClient())
            {
                await client.ConnectAsync(ipAddress, port);

                using (var networkStream = client.GetStream())
                {
                    await networkStream.WriteAsync(
                        bytesToSend, 0, bytesToSend.Length
                    );
                }
            }
        }

        public async Task SendBroadcastAsync<T>(string type, T data)
        {
            List<(string ip, int port)> peersCopy;

            lock (_peersLock)
            {
                peersCopy = new List<(string ip, int port)>(_peers);
            }

            foreach (var peer in peersCopy)
            {
                await SendMessageAsync(type, data, peer.ip, peer.port);
            }
        }

        public Task SendBlockAsync(
            Block block,
            string ipAddress,
            int port)
        {
            return SendMessageAsync("Block", block, ipAddress, port);
        }

        public Task BroadcastTransactionAsync(Transaction transaction)
        {
            return SendBroadcastAsync("Transaction", transaction);
        }

        private async Task ListenAsync()
        {
            while (_isListening)
            {
                TcpClient client = null;

                try
                {
                    client = await _listener.AcceptTcpClientAsync();

                    using (client)
                    using (NetworkStream stream = client.GetStream())
                    using (var memoryStream = new MemoryStream())
                    {
                        await stream.CopyToAsync(memoryStream);

                        byte[] messageData = memoryStream.ToArray();

                        if (messageData.Length == 0)
                            continue;

                        NetworkMessage message =
                            JsonSerializer.Deserialize<NetworkMessage>(
                                messageData,
                                _jsonOptions
                            );

                        if (message == null)
                        {
                            Console.WriteLine(
                                "P2P message rejected: invalid message."
                            );
                            continue;
                        }

                        ProcessMessage(message);
                    }
                }
                catch (ObjectDisposedException)
                {
                    if (_isListening)
                        Console.WriteLine("P2P listener was closed.");
                }
                catch (SocketException ex)
                {
                    if (_isListening)
                        Console.WriteLine($"P2P socket error: {ex.Message}");
                }
                catch (JsonException ex)
                {
                    Console.WriteLine($"P2P JSON error: {ex.Message}");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"P2P receive error: {ex.Message}");
                }
                finally
                {
                    client?.Dispose();
                }
            }
        }

        private void ProcessMessage(NetworkMessage networkMessage)
        {
            switch (networkMessage.Type)
            {
                case "Block":
                    HandleBlock(networkMessage.Data);
                    break;

                case "Transaction":
                    HandleTransaction(networkMessage.Data);
                    break;

                default:
                    Console.WriteLine(
                        $"Unknown message type: {networkMessage.Type}"
                    );
                    break;
            }
        }

        private void HandleTransaction(JsonElement jsonElement)
        {
            Transaction transaction;

            try
            {
                transaction = jsonElement.Deserialize<Transaction>(
                    _jsonOptions
                );
            }
            catch (JsonException ex)
            {
                Console.WriteLine(
                    $"P2P: transaction deserialization failed: {ex.Message}"
                );
                return;
            }

            if (transaction == null)
            {
                Console.WriteLine("P2P: received transaction is empty.");
                return;
            }

            var result = _mempool.AddTransaction(
                transaction,
                _blockChain.Chain
            );

            if (result.isValid)
            {
                Console.WriteLine(
                    $"P2P: transaction received and accepted. TxId: {transaction.Id}"
                );
            }
            else
            {
                Console.WriteLine(
                    $"P2P: transaction rejected. TxId: {transaction.Id}. Reason: {result.errorMessage}"
                );
            }
        }

        private void HandleBlock(JsonElement jsonElement)
        {
            Block block;

            try
            {
                block = jsonElement.Deserialize<Block>(_jsonOptions);
            }
            catch (JsonException ex)
            {
                Console.WriteLine(
                    $"P2P: block deserialization failed: {ex.Message}"
                );
                return;
            }

            if (block == null)
            {
                Console.WriteLine("P2P: received block is empty.");
                return;
            }

            lock (_blockChain)
            {
                if (_blockChain.TryAddBlock(block, out string errorMessage))
                {
                    Console.WriteLine(
                        $"P2P: block #{block.Index} received and accepted."
                    );
                }
                else
                {
                    Console.WriteLine(
                        $"P2P: block rejected. Reason: {errorMessage}"
                    );
                }
            }
        }
    }
}
