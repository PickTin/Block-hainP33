
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.Json;
using System.Threading;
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
        private readonly int _localPort;
        private readonly HashSet<IPAddress> _localAddresses;
        private readonly MerkleService _merkleService = new MerkleService();
        private readonly TransactionService _transactionService = new TransactionService();

        private readonly List<(string ip, int port)> _peers =
            new List<(string ip, int port)>();

        private readonly object _peersLock = new object();
        private readonly object _knownLock = new object();

        private readonly HashSet<string> _knownBlocks =
            new HashSet<string>();

        private readonly HashSet<string> _knownTransactions =
            new HashSet<string>();

        private volatile bool _isListening;

        public event Action? StateChanged;

        public P2pService(BlockChain blockChain, int port, Mempool mempool)
        {
            _blockChain = blockChain ??
                throw new ArgumentNullException(nameof(blockChain));

            _mempool = mempool ??
                throw new ArgumentNullException(nameof(mempool));

            if (port < 1 || port > 65535)
                throw new ArgumentException("Invalid local port.");

            _localPort = port;
            _listener = new TcpListener(IPAddress.IPv6Any, port);
            _listener.Server.DualMode = true;
            _localAddresses = NetworkInterface.GetAllNetworkInterfaces()
                .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses)
                .Select(entry => NormalizeAddress(entry.Address))
                .ToHashSet();

            _jsonOptions = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            };

            RememberCurrentData();
        }

        private void RememberCurrentData()
        {
            lock (_blockChain.StateLock)
            lock (_knownLock)
            {
                foreach (var block in _blockChain.Chain)
                {
                    if (!string.IsNullOrWhiteSpace(block.Hash))
                        _knownBlocks.Add(block.Hash);

                    foreach (var transaction in block.Transactions)
                    {
                        if (!string.IsNullOrWhiteSpace(transaction.Id))
                            _knownTransactions.Add(transaction.Id);
                    }
                }

                foreach (var transaction in _mempool.Pending)
                {
                    if (!string.IsNullOrWhiteSpace(transaction.Id))
                        _knownTransactions.Add(transaction.Id);
                }
            }
        }

        private static IPAddress NormalizeAddress(IPAddress address)
        {
            return address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        }

        public bool AddPeer(string ip, int port)
        {
            if (!IPAddress.TryParse(ip, out var address) || port is < 1 or > 65535)
                return false;

            address = NormalizeAddress(address);
            if (address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any) ||
                (port == _localPort && (IPAddress.IsLoopback(address) || _localAddresses.Contains(address))))
                return false;

            string normalizedIp = address.ToString();
            lock (_peersLock)
            {
                if (_peers.Contains((normalizedIp, port)))
                    return false;

                _peers.Add((normalizedIp, port));
            }

            Console.WriteLine($"P2P: peer added: {normalizedIp}:{port}");
            StateChanged?.Invoke();
            return true;
        }

        public List<NodePeerData> GetPeers()
        {
            var result = new List<NodePeerData>();

            lock (_peersLock)
            {
                foreach (var peer in _peers)
                {
                    result.Add(new NodePeerData
                    {
                        Ip = peer.ip,
                        Port = peer.port
                    });
                }
            }

            return result;
        }

        public void LoadPeers(IEnumerable<NodePeerData> peers)
        {
            if (peers == null)
                return;

            foreach (var peer in peers)
            {
                if (peer == null ||
                    string.IsNullOrWhiteSpace(peer.Ip) ||
                    peer.Port < 1 ||
                    peer.Port > 65535)
                {
                    continue;
                }

                AddPeer(peer.Ip, peer.Port);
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

            // Automatically discover other nodes after startup.
            _ = Task.Run(DiscoverPeersAsync);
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

            using var timeout =
                new CancellationTokenSource(TimeSpan.FromSeconds(5));

            using (var client = new TcpClient())
            {
                await client.ConnectAsync(
                    ipAddress, port, timeout.Token);

                using (var networkStream = client.GetStream())
                {
                    await networkStream.WriteAsync(
                        bytesToSend, 0, bytesToSend.Length, timeout.Token);
                }
            }
        }

        public async Task<NetworkMessage?> RequestMessageAsync<T>(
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

            using var timeout =
                new CancellationTokenSource(TimeSpan.FromSeconds(5));

            using (var client = new TcpClient())
            {
                await client.ConnectAsync(
                    ipAddress, port, timeout.Token);

                using (var stream = client.GetStream())
                {
                    await stream.WriteAsync(
                        bytesToSend, 0, bytesToSend.Length, timeout.Token);

                    client.Client.Shutdown(SocketShutdown.Send);

                    using (var memoryStream = new MemoryStream())
                    {
                        await stream.CopyToAsync(
                            memoryStream, 81920, timeout.Token);

                        if (memoryStream.Length == 0)
                            return null;

                        return JsonSerializer.Deserialize<NetworkMessage>(
                            memoryStream.ToArray(),
                            _jsonOptions
                        );
                    }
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
                try
                {
                    await SendMessageAsync(
                        type, data, peer.ip, peer.port);
                }
                catch (Exception ex)
                {
                    Console.WriteLine(
                        $"P2P: sending to {peer.ip}:{peer.port} failed: {ex.Message}");
                }
            }
        }

        public Task SendBlockAsync(
            Block block,
            string ipAddress,
            int port)
        {
            if (block == null)
                throw new ArgumentNullException(nameof(block));

            if (!string.IsNullOrWhiteSpace(block.Hash))
            {
                lock (_knownLock)
                {
                    _knownBlocks.Add(block.Hash);
                }
            }

            return SendMessageAsync("Block", block, ipAddress, port);
        }

        public Task BroadcastBlockAsync(Block block)
        {
            if (block == null)
                throw new ArgumentNullException(nameof(block));

            lock (_knownLock)
            {
                if (!_knownBlocks.Add(block.Hash))
                    return Task.CompletedTask;
            }

            return SendBroadcastAsync("Block", block);
        }

        public Task BroadcastTransactionAsync(Transaction transaction)
        {
            if (transaction == null)
                throw new ArgumentNullException(nameof(transaction));

            lock (_knownLock)
            {
                if (!_knownTransactions.Add(transaction.Id))
                    return Task.CompletedTask;
            }

            return SendBroadcastAsync("Transaction", transaction);
        }

        // Discovers the network by exchanging peer lists.
        public async Task DiscoverPeersAsync()
        {
            var queue = new Queue<(string ip, int port)>();
            var visited = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);

            lock (_peersLock)
            {
                foreach (var peer in _peers)
                    queue.Enqueue(peer);
            }

            if (queue.Count == 0)
            {
                Console.WriteLine("P2P: no bootstrap peers available.");
                return;
            }

            Console.WriteLine("P2P: starting peer discovery.");

            while (queue.Count > 0)
            {
                var peer = queue.Dequeue();
                string peerKey = $"{peer.ip}:{peer.port}";

                if (!visited.Add(peerKey))
                    continue;

                try
                {
                    Console.WriteLine(
                        $"P2P: connecting to {peer.ip}:{peer.port}");

                    // HELLO announces this node and requests known peers.
                    var response = await RequestMessageAsync(
                        "HELLO",
                        new NodePeerData
                        {
                            Ip = "",
                            Port = _localPort
                        },
                        peer.ip,
                        peer.port
                    );

                    if (response == null || response.Type != "PEERS")
                        continue;

                    var discoveredPeers =
                        response.Data.Deserialize<List<NodePeerData>>(
                            _jsonOptions);

                    if (discoveredPeers == null)
                        continue;

                    foreach (var discovered in discoveredPeers)
                    {
                        if (discovered == null ||
                            string.IsNullOrWhiteSpace(discovered.Ip) ||
                            discovered.Port < 1 ||
                            discovered.Port > 65535)
                        {
                            continue;
                        }

                        if (AddPeer(discovered.Ip, discovered.Port))
                        {
                            var address = NormalizeAddress(IPAddress.Parse(discovered.Ip));
                            queue.Enqueue((address.ToString(), discovered.Port));
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine(
                        $"P2P: peer discovery failed for {peer.ip}:{peer.port}: {ex.Message}");
                }
            }

            Console.WriteLine(
                $"P2P: discovery completed. Known peers: {GetPeers().Count}");

            // Synchronize data after discovering the network.
            await SyncChainAsync();
        }

        private async Task ListenAsync()
        {
            while (_isListening)
            {
                TcpClient? client = null;

                try
                {
                    client = await _listener.AcceptTcpClientAsync();

                    string remoteIp = NormalizeAddress(
                        ((IPEndPoint)client.Client.RemoteEndPoint!).Address).ToString();

                    using (client)
                    using (NetworkStream stream = client.GetStream())
                    using (var memoryStream = new MemoryStream())
                    {
                        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                        await stream.CopyToAsync(memoryStream, timeout.Token);

                        byte[] messageData = memoryStream.ToArray();

                        if (messageData.Length == 0)
                            continue;

                        NetworkMessage? message =
                            JsonSerializer.Deserialize<NetworkMessage>(
                                messageData,
                                _jsonOptions
                            );

                        if (message == null)
                        {
                            Console.WriteLine(
                                "P2P message rejected: invalid message.");
                            continue;
                        }

                        NetworkMessage? response =
                            ProcessMessage(message, remoteIp);

                        if (response != null)
                        {
                            var responseJson = JsonSerializer.Serialize(
                                response, _jsonOptions);

                            var responseBytes =
                                Encoding.UTF8.GetBytes(responseJson);

                            await stream.WriteAsync(
                                responseBytes, timeout.Token);
                        }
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

        private NetworkMessage? ProcessMessage(
            NetworkMessage networkMessage,
            string remoteIp)
        {
            switch (networkMessage.Type)
            {
                case "Block":
                    HandleBlock(networkMessage.Data);
                    return null;

                case "Transaction":
                    HandleTransaction(networkMessage.Data);
                    return null;

                case "GET_CHAIN":
                    lock (_blockChain.StateLock)
                    {
                        return new NetworkMessage
                        {
                            Type = "CHAIN",
                            Data = JsonSerializer.SerializeToElement(_blockChain.Chain)
                        };
                    }

                case "GET_TX_PROOF":
                    var transactionId = networkMessage.Data.Deserialize<string>(_jsonOptions);
                    return new NetworkMessage
                    {
                        Type = "TX_PROOF",
                        Data = JsonSerializer.SerializeToElement(FindTransaction(transactionId))
                    };

                case "HELLO":
                    var newPeer =
                        networkMessage.Data.Deserialize<NodePeerData>(
                            _jsonOptions);

                    if (newPeer != null &&
                        newPeer.Port >= 1 &&
                        newPeer.Port <= 65535)
                    {
                        // Use the actual IP of the connecting node.
                        AddPeer(remoteIp, newPeer.Port);

                        Console.WriteLine(
                            $"P2P: node announced itself: {remoteIp}:{newPeer.Port}");
                    }

                    return new NetworkMessage
                    {
                        Type = "PEERS",
                        Data = JsonSerializer.SerializeToElement(
                            GetPeers())
                    };

                case "GET_PEERS":
                    return new NetworkMessage
                    {
                        Type = "PEERS",
                        Data = JsonSerializer.SerializeToElement(
                            GetPeers())
                    };

                case "GET_MEMPOOL":
                    return new NetworkMessage
                    {
                        Type = "MEMPOOL",
                        Data = JsonSerializer.SerializeToElement(
                            _mempool.Pending.ToList())
                    };

                default:
                    Console.WriteLine(
                        $"Unknown message type: {networkMessage.Type}");

                    return null;
            }
        }

        private void HandleTransaction(JsonElement jsonElement)
        {
            Transaction? transaction;

            try
            {
                transaction =
                    jsonElement.Deserialize<Transaction>(_jsonOptions);
            }
            catch (JsonException ex)
            {
                Console.WriteLine(
                    $"P2P: transaction deserialization failed: {ex.Message}");
                return;
            }

            if (transaction == null ||
                string.IsNullOrWhiteSpace(transaction.Id))
            {
                Console.WriteLine(
                    "P2P: received transaction is empty or invalid.");
                return;
            }

            lock (_knownLock)
            {
                if (_knownTransactions.Contains(transaction.Id))
                    return;
            }

            (bool isValid, string errorMessage) result;
            lock (_blockChain.StateLock)
                result = _mempool.AddTransaction(transaction, _blockChain.Chain);

            if (result.isValid)
            {
                lock (_knownLock)
                {
                    _knownTransactions.Add(transaction.Id);
                }

                Console.WriteLine(
                    $"P2P: transaction received and accepted. TxId: {transaction.Id}");

                StateChanged?.Invoke();

                // Relay the transaction to other peers.
                _ = SendBroadcastAsync("Transaction", transaction);
            }
            else
            {
                Console.WriteLine(
                    $"P2P: transaction rejected. TxId: {transaction.Id}. Reason: {result.errorMessage}");
            }
        }

        private void HandleBlock(JsonElement jsonElement)
        {
            Block? block;

            try
            {
                block = jsonElement.Deserialize<Block>(_jsonOptions);
            }
            catch (JsonException ex)
            {
                Console.WriteLine(
                    $"P2P: block deserialization failed: {ex.Message}");
                return;
            }

            if (block == null || string.IsNullOrWhiteSpace(block.Hash))
            {
                Console.WriteLine("P2P: received block is empty or invalid.");
                return;
            }

            lock (_knownLock)
            {
                if (_knownBlocks.Contains(block.Hash))
                    return;
            }

            bool accepted;

            lock (_blockChain.StateLock)
            {
                accepted = _blockChain.TryAddBlock(
                    block, out string errorMessage);

                if (accepted)
                    _mempool.Revalidate(_blockChain.Chain);
                else
                {
                    Console.WriteLine(
                        $"P2P: block rejected. Reason: {errorMessage}");
                }
            }

            if (accepted)
            {
                lock (_knownLock)
                {
                    _knownBlocks.Add(block.Hash);

                    foreach (var transaction in block.Transactions)
                        _knownTransactions.Add(transaction.Id);
                }

                Console.WriteLine(
                    $"P2P: block #{block.Index} received and accepted.");

                StateChanged?.Invoke();

                // Relay the block to other peers.
                _ = SendBroadcastAsync("Block", block);
            }
        }

        private TransactionProofData FindTransaction(string? transactionId)
        {
            if (string.IsNullOrWhiteSpace(transactionId))
                return new TransactionProofData();

            lock (_blockChain.StateLock)
            {
                if (_blockChain.IsConsensusValid())
                {
                    foreach (var block in _blockChain.Chain)
                    {
                        int position = block.Transactions.FindIndex(tx => tx.Id == transactionId);
                        if (position >= 0)
                            return new TransactionProofData
                            {
                                Transaction = block.Transactions[position],
                                BlockIndex = block.Index,
                                BlockHash = block.Hash,
                                Proof = _merkleService.GenerateProof(block.Transactions, position)
                            };
                    }
                }

                _mempool.RemoveExpiredTransactions();
                return new TransactionProofData
                {
                    Transaction = _mempool.Pending.FirstOrDefault(tx => tx.Id == transactionId)
                };
            }
        }

        private TransactionLookupResult? CheckTransactionProof(
            string transactionId, TransactionProofData? data, string source)
        {
            var transaction = data?.Transaction;
            if (transaction == null || transaction.Id != transactionId)
                return null;

            if (!_transactionService.ValidateTransaction(transaction).isValid)
                return null;

            if (data!.BlockIndex == null)
                return transaction.IsCoinbase ? null :
                    new TransactionLookupResult(data, "Transaction found in Mempool.", source);

            lock (_blockChain.StateLock)
            {
                var block = _blockChain.GetBlockByIndex(data.BlockIndex.Value);
                if (block == null || block.Hash != data.BlockHash)
                    return new TransactionLookupResult(data,
                        "The matching block is missing from the local chain. Synchronize with option 21.", source);

                if (!_blockChain.IsConsensusValid())
                    return new TransactionLookupResult(data, "The local chain failed consensus validation.", source);

                if (!_merkleService.VerifyProof(
                transaction,
                data.Proof,
                block.MerkleRoot))
                    return new TransactionLookupResult(data, "The proof does not match the local Merkle Root.", source);

                int confirmations = _blockChain.Chain[^1].Index - block.Index + 1;
                return new TransactionLookupResult(data, "Proof verified against the local blockchain.",
                    source, true, confirmations, block.MerkleRoot);
            }
        }

        public async Task<TransactionLookupResult> RequestTransactionProofAsync(
            string transactionId, bool requestPeersFirst)
        {
            var local = CheckTransactionProof(transactionId, FindTransaction(transactionId), "Local node");
            if (!requestPeersFirst && local != null)
                return local;

            var best = local;
            foreach (var peer in GetPeers())
            {
                try
                {
                    var response = await RequestMessageAsync("GET_TX_PROOF", transactionId, peer.Ip, peer.Port);
                    if (response?.Type != "TX_PROOF")
                        continue;

                    var remote = CheckTransactionProof(transactionId,
                        response.Data.Deserialize<TransactionProofData>(_jsonOptions), $"{peer.Ip}:{peer.Port}");

                    if (remote?.Verified == true)
                        return remote;

                    if (best?.Data?.BlockIndex == null && remote != null)
                        best = remote;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"P2P: proof request to {peer.Ip}:{peer.Port} failed: {ex.Message}");
                }
            }

            if (requestPeersFirst && local?.Verified == true)
                return local with { Message = "No verified peer proof was received. Showing the locally verified proof." };

            return best ?? new TransactionLookupResult(null, "Transaction not found.");
        }

        public async Task SyncChainAsync()
        {
            List<(string ip, int port)> peersCopy;

            lock (_peersLock)
            {
                peersCopy = new List<(string ip, int port)>(_peers);
            }

            if (peersCopy.Count == 0)
            {
                Console.WriteLine("P2P: no peers available.");
                return;
            }

            foreach (var peer in peersCopy)
            {
                try
                {
                    Console.WriteLine(
                        $"P2P: requesting chain from {peer.ip}:{peer.port}");

                    var response = await RequestMessageAsync(
                        "GET_CHAIN",
                        "",
                        peer.ip,
                        peer.port
                    );

                    if (response == null || response.Type != "CHAIN")
                    {
                        Console.WriteLine("P2P: invalid chain response.");
                        continue;
                    }

                    var newChain =
                        response.Data.Deserialize<List<Block>>(
                            _jsonOptions);

                    if (newChain == null)
                    {
                        Console.WriteLine("P2P: received empty chain.");
                        continue;
                    }

                    bool replaced = _blockChain.TryReplaceChain(
                        newChain,
                        _mempool
                    );

                    if (replaced)
                    {
                        Console.WriteLine(
                            $"P2P: blockchain synchronized. Blocks: {newChain.Count}");

                        RememberCurrentData();
                        StateChanged?.Invoke();
                    }
                    else
                    {
                        Console.WriteLine(
                            "P2P: received chain was not accepted. " +
                            "It may have less cumulative work or be invalid.");
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine(
                        $"P2P: synchronization with {peer.ip}:{peer.port} failed: {ex.Message}");
                }
            }

            await SyncMempoolAsync();
        }

        public async Task SyncMempoolAsync()
        {
            List<(string ip, int port)> peersCopy;

            lock (_peersLock)
            {
                peersCopy = new List<(string ip, int port)>(_peers);
            }

            foreach (var peer in peersCopy)
            {
                try
                {
                    var response = await RequestMessageAsync(
                        "GET_MEMPOOL",
                        "",
                        peer.ip,
                        peer.port
                    );

                    if (response == null || response.Type != "MEMPOOL")
                        continue;

                    var transactions =
                        response.Data.Deserialize<List<Transaction>>(
                            _jsonOptions);

                    if (transactions == null)
                        continue;

                    int added = 0;

                    foreach (var transaction in transactions)
                    {
                        if (transaction == null ||
                            string.IsNullOrWhiteSpace(transaction.Id))
                        {
                            continue;
                        }

                        lock (_knownLock)
                        {
                            if (_knownTransactions.Contains(transaction.Id))
                                continue;
                        }

                        (bool isValid, string errorMessage) result;
                        lock (_blockChain.StateLock)
                            result = _mempool.AddTransaction(transaction, _blockChain.Chain);

                        if (result.isValid)
                        {
                            lock (_knownLock)
                            {
                                _knownTransactions.Add(transaction.Id);
                            }

                            added++;
                        }
                    }

                    if (added > 0)
                    {
                        Console.WriteLine(
                            $"P2P: received {added} transactions from {peer.ip}:{peer.port}");

                        StateChanged?.Invoke();
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine(
                        $"P2P: Mempool synchronization with {peer.ip}:{peer.port} failed: {ex.Message}");
                }
            }
        }
    }
}
