
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace BlockChainP33.Services
{
    public class NodeStorageService
    {
        private readonly string _nodeDirectory;
        private readonly HashSet<string> _invalidFiles = new HashSet<string>();

        private readonly JsonSerializerOptions _jsonOptions =
            new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNameCaseInsensitive = true
            };

        public NodeStorageService(int port)
        {
            _nodeDirectory = Path.Combine(
                AppContext.BaseDirectory,
                "NodeData",
                $"Node{port}"
            );

            Directory.CreateDirectory(_nodeDirectory);
        }

        // Saves the blockchain, mempool, wallets, settings and peers.
        public void SaveAll(
            BlockChain blockchain,
            Mempool mempool,
            IEnumerable<Wallet> wallets,
            string activeWalletAddress,
            IEnumerable<NodePeerData> peers)
        {
            lock (blockchain.StateLock)
            {
                SaveJson(
                    "blockchain.json",
                    new BlockchainStorageData
                    {
                        Blocks = blockchain.Chain,
                        CurrentDifficulty = blockchain.CurrentDifficulty
                    }
                );

                SaveJson("mempool.json", new MempoolStorageData(mempool.SnapshotForStorage()));

                var walletData = wallets.Select(wallet =>
                    new WalletStorageData
                    {
                        Name = wallet.Name,
                        Address = wallet.Address,
                        PublicKey = Convert.ToBase64String(wallet.PublicKey),
                        PrivateKey = Convert.ToBase64String(
                            wallet.ExportPrivateKey())
                    }).ToList();

                SaveJson("wallets.json", walletData);

                SaveJson(
                    "settings.json",
                    new NodeSettingsData
                    {
                        ActiveWalletAddress = activeWalletAddress
                    }
                );

                SaveJson("peers.json", peers.ToList());
            }
        }

        // Restores the blockchain and validates it before accepting it.
        public bool LoadBlockchain(
            BlockChain blockchain,
            out string errorMessage)
        {
            var data = LoadJson<BlockchainStorageData>("blockchain.json");

            if (data == null || data.Blocks == null)
            {
                if (data != null)
                    _invalidFiles.Add("blockchain.json");

                errorMessage = "Blockchain file was not found or is invalid.";
                return false;
            }

            if (blockchain.TryRestoreState(data.Blocks, data.CurrentDifficulty, out errorMessage))
                return true;

            _invalidFiles.Add("blockchain.json");
            return false;
        }

        // Restores wallets and verifies their keys.
        public List<Wallet> LoadWallets()
        {
            var data = LoadJson<List<WalletStorageData>>("wallets.json");

            var wallets = new List<Wallet>();

            if (data == null)
                return wallets;

            var walletService = new WalletService();

            foreach (var item in data)
            {
                try
                {
                    byte[] publicKey =
                        Convert.FromBase64String(item.PublicKey);

                    byte[] privateKey =
                        Convert.FromBase64String(item.PrivateKey);

                    if (walletService.GetAddress(publicKey) != item.Address)
                        throw new CryptographicException("Wallet address does not match its public key.");

                    using var ecdsa = ECDsa.Create();
                    ecdsa.ImportECPrivateKey(privateKey, out _);

                    byte[] derivedPublicKey =
                        ecdsa.ExportSubjectPublicKeyInfo();

                    if (!derivedPublicKey.SequenceEqual(publicKey))
                        throw new CryptographicException("Wallet keys do not match.");

                    wallets.Add(new Wallet(
                        item.Name,
                        item.Address,
                        publicKey,
                        privateKey
                    ));
                }
                catch (Exception ex) when (
                    ex is FormatException ||
                    ex is CryptographicException ||
                    ex is ArgumentException ||
                    ex is NullReferenceException)
                {
                    _invalidFiles.Add("wallets.json");
                    Console.WriteLine($"Invalid wallet data was skipped: {ex.Message}");
                }
            }

            return wallets;
        }

        // Restores pending transactions and validates each one.
        public void LoadMempool(Mempool mempool, List<Block> chain)
        {
            using var json = LoadJson<JsonDocument>("mempool.json");
            if (json == null)
                return;

            try
            {
                var root = json.RootElement;
                var entries = root.ValueKind == JsonValueKind.Array
                    ? root.Deserialize<List<Transaction>>(_jsonOptions)?
                        .Select(tx => new MempoolStorageEntry(tx, DateTime.UtcNow)).ToList()
                    : root.Deserialize<MempoolStorageData>(_jsonOptions)?.Pending;

                if (entries == null)
                {
                    _invalidFiles.Add("mempool.json");
                    return;
                }

                foreach (var entry in entries)
                {
                    if (entry == null)
                    {
                        _invalidFiles.Add("mempool.json");
                        continue;
                    }

                    var result = mempool.AddTransaction(entry.Transaction, chain, entry.AddedAtUtc);
                    if (!result.isValid)
                        Console.WriteLine($"Mempool transaction skipped: {result.errorMessage}");
                }
            }
            catch (JsonException ex)
            {
                _invalidFiles.Add("mempool.json");
                Console.WriteLine($"Could not load mempool.json: {ex.Message}");
            }
        }

        public string LoadActiveWalletAddress()
        {
            var settings = LoadJson<NodeSettingsData>("settings.json");

            return settings?.ActiveWalletAddress ?? string.Empty;
        }

        public List<NodePeerData> LoadPeers()
        {
            return LoadJson<List<NodePeerData>>("peers.json")
                ?? new List<NodePeerData>();
        }

        private void SaveJson<T>(string fileName, T data)
        {
            string filePath = Path.Combine(_nodeDirectory, fileName);
            string tempPath = filePath + ".tmp";

            if (_invalidFiles.Contains(fileName) && File.Exists(filePath))
            {
                string backupPath = $"{filePath}.{Guid.NewGuid():N}.corrupt";
                File.Copy(filePath, backupPath);
                Console.WriteLine($"Preserved damaged state file: {Path.GetFileName(backupPath)}");
                _invalidFiles.Remove(fileName);
            }

            string json = JsonSerializer.Serialize(data, _jsonOptions);

            File.WriteAllText(tempPath, json);

            // Replace the previous file only after the new file is written.
            File.Move(tempPath, filePath, true);
        }

        private T? LoadJson<T>(string fileName) where T : class
        {
            string filePath = Path.Combine(_nodeDirectory, fileName);

            if (!File.Exists(filePath))
                return null;

            try
            {
                string json = File.ReadAllText(filePath);

                var value = JsonSerializer.Deserialize<T>(json, _jsonOptions);
                if (value == null)
                    _invalidFiles.Add(fileName);

                return value;
            }
            catch (Exception ex) when (
                ex is IOException ||
                ex is UnauthorizedAccessException ||
                ex is JsonException)
            {
                _invalidFiles.Add(fileName);
                Console.WriteLine($"Could not load {fileName}: {ex.Message}");

                return null;
            }
        }
    }

    public sealed record MempoolStorageEntry(Transaction Transaction, DateTime AddedAtUtc);

    public sealed record MempoolStorageData(List<MempoolStorageEntry> Pending);

    public class BlockchainStorageData
    {
        public List<Block> Blocks { get; set; } = new List<Block>();

        public int CurrentDifficulty { get; set; }
    }

    public class WalletStorageData
    {
        public string Name { get; set; } = string.Empty;

        public string Address { get; set; } = string.Empty;

        public string PublicKey { get; set; } = string.Empty;

        public string PrivateKey { get; set; } = string.Empty;
    }

    public class NodeSettingsData
    {
        public string ActiveWalletAddress { get; set; } = string.Empty;
    }

    public class NodePeerData
    {
        public string Ip { get; set; } = string.Empty;

        public int Port { get; set; }
    }
}
