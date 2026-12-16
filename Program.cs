
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BlockChainP33.Services;
namespace BlockChainP33
{
    class Program
    {
        static async Task Main(string[] args)
        {
            Console.Write("Enter your node port: ");
            if (!TryReadPort(out int port))
            {
                Console.WriteLine("Invalid port.");
                return;
            }

            Console.Write("Enter bootstrap IP (Enter to skip): ");
            string peerIp = (Console.ReadLine() ?? "").Trim();
            int otherPort = 0;
            if (peerIp.Length > 0)
            {
                Console.Write("Enter bootstrap port: ");
                if (!System.Net.IPAddress.TryParse(peerIp, out _) || !TryReadPort(out otherPort))
                {
                    Console.WriteLine("Invalid bootstrap IP or port.");
                    return;
                }
            }

            var displayService = new DisplayService();

            
            var transactionService = new TransactionService();
            var mempool = new Mempool(transactionService);
            var walletService = new WalletService();
            var balanceService = new BalanceService();

            // Create storage for this node.
            var storageService = new NodeStorageService(port);

            // Create blockchain before initializing P2P.
            var blockChainService4 = new BlockChain();

            // Restore blockchain.
            if (storageService.LoadBlockchain(blockChainService4, out string loadError))
            {
                Console.WriteLine("Blockchain restored successfully.");
            }
            else
            {
                Console.WriteLine($"Blockchain was not restored: {loadError}");
                Console.WriteLine("Starting with a new blockchain.");
            }

            // Restore wallets.
            var wallets = storageService.LoadWallets();

            Wallet bobwallet = wallets.FirstOrDefault(w => w.Name == "Bob")
                ?? walletService.CreateWallet("Bob");

            Wallet alicewallet = wallets.FirstOrDefault(w => w.Name == "Alice")
                ?? walletService.CreateWallet("Alice");

            Wallet charliewallet = wallets.FirstOrDefault(w => w.Name == "Charlie")
                ?? walletService.CreateWallet("Charlie");

            // Add missing default wallets.
            if (!wallets.Any(w => w.Address == bobwallet.Address))
                wallets.Add(bobwallet);

            if (!wallets.Any(w => w.Address == alicewallet.Address))
                wallets.Add(alicewallet);

            if (!wallets.Any(w => w.Address == charliewallet.Address))
                wallets.Add(charliewallet);

            // Restore pending transactions.
            storageService.LoadMempool(mempool, blockChainService4.Chain);

            // Restore active wallet.
            string activeWalletAddress = storageService.LoadActiveWalletAddress();

            Wallet activeWallet = wallets.FirstOrDefault(
                w => w.Address == activeWalletAddress
            ) ?? alicewallet;

            activeWalletAddress = activeWallet.Address;
            var concertOrders = new List<ConcertOrder>();
            int nextTicketNumber = 1;
            Console.WriteLine("Wallets restored:");
            Console.WriteLine($"Alice: {alicewallet.Address}");
            Console.WriteLine($"Bob: {bobwallet.Address}");
            Console.WriteLine($"Charlie: {charliewallet.Address}");
            Console.WriteLine($"Active wallet: {activeWallet.Name}");
            Console.WriteLine($"Pending transactions: {mempool.Pending.Count}");

            // Initialize P2P after restoring the node state.
            var p2pService = new P2pService(
                blockChainService4,
                port,
                mempool
            );

            // Restore known peers and add the configured peer.
            p2pService.LoadPeers(storageService.LoadPeers());
            if (otherPort != 0)
                p2pService.AddPeer(peerIp, otherPort);

            bool SaveNodeState()
            {
                lock (blockChainService4.StateLock)
                {
                    try
                    {
                        storageService.SaveAll(
                            blockChainService4, mempool, wallets, activeWalletAddress, p2pService.GetPeers());
                        return true;
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Failed to save node state: {ex.Message}");
                        return false;
                    }
                }
            }

            (bool isValid, string errorMessage) QueueTransaction(Transaction transaction)
            {
                lock (blockChainService4.StateLock)
                    return mempool.AddTransaction(transaction, blockChainService4.Chain);
            }

            p2pService.StateChanged += () =>
            {
                if (SaveNodeState())
                    Console.WriteLine("Node state saved after P2P update.");
            };

            try
            {
                p2pService.StartListening();
            }
            catch (System.Net.Sockets.SocketException ex)
            {
                Console.WriteLine($"Could not start the P2P listener: {ex.Message}");
                return;
            }

            SaveNodeState();

            while (true)
            {
                Console.WriteLine("\nSelect an option:");
                Console.WriteLine("0. Exit");
                Console.WriteLine("1. Mine Block");
                Console.WriteLine("2. Add Transaction");
                Console.WriteLine("3. Display Chain");
                Console.WriteLine("4. Display Mempool Transactions");
                Console.WriteLine("5. Validate Chain");
                Console.WriteLine("6. Add 20 Blocks");
                Console.WriteLine("7. Display Wallet Balances");
                Console.WriteLine("8. Compare Mining");
                Console.WriteLine("9. Test Transaction Signature");
                Console.WriteLine("10. Create 5 Event Blocks");
                Console.WriteLine("11. Find Block by Index");
                Console.WriteLine("12. Search Events by Text");
                Console.WriteLine("13. Test Block Tampering on a Demo Chain");
                Console.WriteLine("14. Run Blockchain Audit");
                Console.WriteLine("15. Test Transaction Tampering on a Demo Chain");
                Console.WriteLine("16. Test Forged Transaction");
                Console.WriteLine("17. Economy Audit");
                Console.WriteLine("18. Create Custom Transaction");
                Console.WriteLine("19. Check Current Mining Reward");
                Console.WriteLine("20. Mining Statistics");
                Console.WriteLine("21. Synchronize Blockchain");
                Console.WriteLine("22. Create Wallet");
                Console.WriteLine("23. List Wallets / Select Active Wallet");
                Console.WriteLine("24. Transfer from Active Wallet");
                Console.WriteLine("25. Blockchain Explorer / Merkle Proof");
                Console.WriteLine("26. Create Two Concert Orders");
                Console.WriteLine("27. Submit Second Concert Payment");
                Console.WriteLine("28. Check Concert Orders");
                Console.WriteLine("29. Display Merkle Tree and Proof Length");
                var enter = Console.ReadLine();

                switch (enter)
                {
                    case null:
                    case "0":
                        p2pService.StopListening();
                        Console.WriteLine(SaveNodeState() ? "Node state saved. Goodbye." : "Exiting after a save error.");
                        return;
                    case "1":
                        try
                        {
                            var newBlock = blockChainService4.MineBlock(
                                mempool, activeWallet.Name, activeWallet.Address);

                            SaveNodeState();
                            await p2pService.BroadcastBlockAsync(newBlock);

                            Console.WriteLine(
                                $"Block #{newBlock.Index} mined by {activeWallet.Name}. Reward address: {activeWallet.Address}"
                            );
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"Mining or P2P error: {ex.Message}");
                        }
                        break;
                    
                    case "2":
                        try
                        {
                            var transaction = transactionService.CreateTransaction(
                                bobwallet.Address,
                                charliewallet.Address,
                                10,
                                1,
                                bobwallet
                            );

                            var addResult = QueueTransaction(transaction);

                            if (!addResult.isValid)
                            {
                                Console.WriteLine(
                                    $"Transaction was rejected: {addResult.errorMessage}"
                                );
                                break;
                            }

                            Console.WriteLine(
                                $"Transaction added to local mempool. TxId: {transaction.Id}"
                            );

                            try
                            {
                                SaveNodeState();
                                await p2pService.BroadcastTransactionAsync(transaction);

                                Console.WriteLine(
                                    $"Transaction broadcast completed. TxId: {transaction.Id}"
                                );
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine(
                                    $"Transaction added locally, but P2P sending failed: {ex.Message}"
                                );
                            }
                        }
                        catch (ArgumentException ex)
                        {
                            Console.WriteLine(ex.Message);
                        }
                        break;


                    case "3":
                        lock (blockChainService4.StateLock)
                        {
                            displayService.DisplayChain(blockChainService4);
                        }
                        break;

                    
                    case "4":
                        mempool.RemoveExpiredTransactions();

                        Console.WriteLine("\n========== MEMPOOL ==========");

                        foreach (var transaction in mempool.Pending)
                        {
                            TimeSpan waitingTime = mempool.GetWaitingTime(transaction);

                            Console.WriteLine(
                                $"ID: {transaction.Id}, From: {transaction.From}, " +
                                $"To: {transaction.To}, " +
                                $"Amount: {transaction.Amount}, " +
                                $"Waiting: {waitingTime.TotalSeconds:F1} seconds"
                            );
                        }

                        Console.WriteLine($"Pending transactions: {mempool.Count}");
                        Console.WriteLine($"Total expired removed: {mempool.TotalExpiredRemoved}");
                        Console.WriteLine("=============================");
                        break;


                    case "5":
                        lock (blockChainService4.StateLock)
                        {
                            var validation = blockChainService4.ValidateChainDetailed();

                            if (validation.IsValid)
                            {
                                Console.WriteLine("Blockchain is valid.");
                            }
                            else
                            {
                                Console.WriteLine($"Blockchain is corrupted at block #{validation.InvalidBlockIndex}.");
                                Console.WriteLine($"Reason: {validation.ErrorMessage}");
                            }
                        }
                        break;

                    case "6":
                        try
                        {
                            for (int i = 0; i < 20; i++)
                            {   
                                var minedBlock = blockChainService4.MineBlock(
                                    mempool, activeWallet.Name, activeWallet.Address);

                                Console.WriteLine($"Block #{minedBlock.Index} mined.");

                                try
                                {
                                    SaveNodeState();
                                    await p2pService.BroadcastBlockAsync(minedBlock);
                                }
                                catch (Exception ex)
                                {
                                    Console.WriteLine($"P2P sending failed: {ex.Message}");
                                }
                            }

                            Console.WriteLine("20 blocks mined.");
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"Mining error: {ex.Message}");
                        }
                        break;
                    case "7":
                        lock (blockChainService4.StateLock)
                        {
                            mempool.RemoveExpiredTransactions();
                            Console.WriteLine("\n========== WALLET BALANCES ==========");

                            foreach (Wallet wallet in wallets)
                            {
                                decimal confirmedBalance = balanceService.GetBalance(
                                    wallet.Address,
                                    blockChainService4.Chain
                                );

                                decimal reservedFunds = mempool.Pending
                                    .Where(tx => tx.From == wallet.Address && !tx.IsCoinbase)
                                    .Sum(tx => tx.Amount + tx.Fee);

                                decimal availableBalance = confirmedBalance - reservedFunds;

                                Console.WriteLine($"\nName: {wallet.Name}");
                                Console.WriteLine($"Address: {wallet.Address}");
                                Console.WriteLine($"Confirmed balance: {confirmedBalance}");
                                Console.WriteLine($"Reserved funds: {reservedFunds}");
                                Console.WriteLine($"Available balance: {availableBalance}");

                                if (wallet.Address == activeWallet.Address)
                                    Console.WriteLine("Active wallet: YES");
                            }

                            Console.WriteLine("=====================================");
                        }
                        break;

                    case "8":
                        await CompareMining();
                        break;

                    case "9":
                        TestTransactionSignature(
                            transactionService,
                            alicewallet,
                            bobwallet,
                            charliewallet
                        );
                        break;

                    case "10":
                        try
                        {
                            string[] events =
                            {
                                "User registered: Alice created a new account.",
                                "Purchase completed: Bob bought a laptop for 1200 UAH.",
                                "Funds transferred: Alice sent 50 coins to Charlie.",
                                "Profile updated: Charlie changed his account details.",
                                "Order delivered: Order #1001 was delivered to Bob."
                            };

                            for (int i = 0; i < events.Length; i++)
                            {
                                Block eventBlock = (i % 3) switch
                                {
                                    0 => blockChainService4.AddBlock("Event System", events[i]),
                                    1 => await blockChainService4.AddBlockAsync("Event System", events[i]),
                                    _ => await blockChainService4.AddBlockParallelAsync("Event System", events[i])
                                };

                                SaveNodeState();
                                await p2pService.BroadcastBlockAsync(eventBlock);
                            }

                            Console.WriteLine("Five event blocks were mined and sent to peer.");
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"Event mining or P2P error: {ex.Message}");
                        }
                        break;

                    case "11":
                        Console.Write("Enter block index: ");

                        if (int.TryParse(Console.ReadLine(), out int blockIndex))
                        {
                            lock (blockChainService4.StateLock)
                            {
                                var foundBlock = blockChainService4.GetBlockByIndex(blockIndex);
                                if (foundBlock != null)
                                    displayService.DisplayBlock(foundBlock);
                                else
                                    Console.WriteLine("Block not found.");
                            }
                        }
                        else
                        {
                            Console.WriteLine("Invalid block index.");
                        }
                        break;

                    case "12":
                        Console.Write("Enter text to search in the Data field: ");

                        string keyword = Console.ReadLine() ?? string.Empty;

                        if (string.IsNullOrWhiteSpace(keyword))
                        {
                            Console.WriteLine("Search text cannot be empty.");
                            break;
                        }

                        lock (blockChainService4.StateLock)
                        {
                            var foundBlocks = blockChainService4.SearchByData(keyword);

                            if (foundBlocks.Count == 0)
                            {
                                Console.WriteLine("No events matching this text were found.");
                            }
                            else
                            {
                                foreach (var foundBlock in foundBlocks)
                                    displayService.DisplayBlock(foundBlock);
                            }
                        }
                        break;

                    case "13":
                        try
                        {
                            var tamperChain = new BlockChain();
                            tamperChain.AddBlock("Security Test", "Original demo block data.");

                            if (!tamperChain.TamperWithSecondBlock())
                            {
                                Console.WriteLine("The demo chain has no second block.");
                                break;
                            }

                            Console.WriteLine("The second demo block was modified without recalculating its hash.");
                            var tamperValidation = tamperChain.ValidateChainDetailed();

                            Console.WriteLine($"Demo blockchain is valid: {tamperValidation.IsValid}");
                            Console.WriteLine($"First invalid block: {tamperValidation.InvalidBlockIndex}");
                            Console.WriteLine($"Reason: {tamperValidation.ErrorMessage}");
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"Block tampering test error: {ex.Message}");
                        }
                        break;

                

                    case "14":
                        lock (blockChainService4.StateLock)
                        {
                            blockChainService4.AuditBlockchain(
                                alicewallet,
                                bobwallet,
                                charliewallet
                            );
                        }
                        break;

                    case "15":
                        try
                        {
                            var auditChain = new BlockChain();
                            var auditMempool = new Mempool(transactionService);

                            if (balanceService.GetBalance(
                                    bobwallet.Address,
                                    auditChain.Chain) < 1)
                            {
                                auditChain.AddBlock(
                                    auditMempool,
                                    "Bob",
                                    bobwallet.Address
                                );

                                Console.WriteLine("Coinbase reward created for Bob on the demo chain.");
                            }

                            var testTransaction = transactionService.CreateTransaction(
                                bobwallet.Address,
                                charliewallet.Address,
                                1,
                                bobwallet
                            );

                            var addResult = auditMempool.AddTransaction(
                                testTransaction,
                                auditChain.Chain
                            );

                            if (!addResult.isValid)
                            {
                                Console.WriteLine(
                                    $"Transaction error: {addResult.errorMessage}");
                                break;
                            }

                            auditChain.AddBlock(
                                auditMempool,
                                "Bob",
                                bobwallet.Address
                            );

                            Console.WriteLine(
                                $"Transaction added to block. ID: {testTransaction.Id}");

                            var result =
                                auditChain.TamperTransactionAmountForAudit(
                                    testTransaction.Id
                                );

                            if (!result.Success)
                            {
                                Console.WriteLine("Test transaction was not found.");
                                break;
                            }

                            Console.WriteLine(
                                $"Amount changed in block #{result.BlockIndex}: " +
                                $"{result.OldAmount} -> {result.NewAmount}");

                            Console.WriteLine("\nRunning audit on the demo chain...");

                            auditChain.AuditBlockchain(
                                alicewallet,
                                bobwallet,
                                charliewallet
                            );
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"Audit test error: {ex.Message}");
                        }
                        break;

                    case "16":
                        Console.WriteLine("\nBLOCKCHAIN TRANSACTION SECURITY TEST\n");

                        Console.WriteLine("Alice prepared a transaction for Bob.");

                        var forgedTransaction = new Transaction(
                            alicewallet.Address,
                            bobwallet.Address,
                            10,
                            bobwallet.PublicKey,
                            1
                        );

                        forgedTransaction.Signature = Convert.ToBase64String(
                            bobwallet.Sign(forgedTransaction.GetDataToSign())
                        );

                        Console.WriteLine("Bob attempted to authorize the transaction.");

                        var forgedValidation = transactionService.ValidateTransaction(
                            forgedTransaction
                        );

                        Console.WriteLine(
                            $"Transaction verification: {(forgedValidation.isValid ? "PASSED" : "FAILED")}"
                        );

                        Console.WriteLine(
                            $"Reason: {forgedValidation.errorMessage}"
                        );

                        var signatureTestMempool = new Mempool(transactionService);
                        var forgedAddResult = signatureTestMempool.AddTransaction(forgedTransaction);

                        if (!forgedAddResult.isValid)
                        {
                            Console.WriteLine(
                                $"Mempool rejected the transaction: {forgedAddResult.errorMessage}"
                            );
                        }
                        else
                        {
                            Console.WriteLine(
                                "Warning: The transaction was accepted into the mempool."
                            );
                        }

                        Console.WriteLine("\nBLOCKCHAIN AUDIT");

                        lock (blockChainService4.StateLock)
                        {
                            blockChainService4.AuditBlockchain(alicewallet, bobwallet, charliewallet);
                        }

                        Console.WriteLine("\nSecurity test completed.");
                        break;

                    case "17":
                        lock (blockChainService4.StateLock)
                        {
                            blockChainService4.EconomyAudit(
                                alicewallet,
                                bobwallet,
                                charliewallet
                            );
                        }
                        break;

                    case "18":
                        Console.WriteLine("\n========== CREATE CUSTOM TRANSACTION ==========");

                        Console.WriteLine("Select sender:");
                        Console.WriteLine("1. Alice");
                        Console.WriteLine("2. Bob");
                        Console.WriteLine("3. Charlie");

                        Wallet? sender = SelectWallet(
                            Console.ReadLine(),
                            alicewallet,
                            bobwallet,
                            charliewallet
                        );

                        if (sender == null)
                        {
                            Console.WriteLine("Invalid sender.");
                            break;
                        }

                        Console.WriteLine("\nSelect recipient:");
                        Console.WriteLine("1. Alice");
                        Console.WriteLine("2. Bob");
                        Console.WriteLine("3. Charlie");

                        Wallet? recipient = SelectWallet(
                            Console.ReadLine(),
                            alicewallet,
                            bobwallet,
                            charliewallet
                        );

                        if (recipient == null)
                        {
                            Console.WriteLine("Invalid recipient.");
                            break;
                        }

                        if (sender.Address == recipient.Address)
                        {
                            Console.WriteLine("Sender and recipient cannot be the same.");
                            break;
                        }

                        Console.Write("Enter transaction amount: ");

                        if (!decimal.TryParse(
                                Console.ReadLine(),
                                out decimal amount) || amount <= 0)
                        {
                            Console.WriteLine("Invalid amount.");
                            break;
                        }

                        Console.Write("Enter transaction fee: ");

                        if (!decimal.TryParse(
                                Console.ReadLine(),
                                out decimal fee) || fee < 0)
                        {
                            Console.WriteLine("Invalid fee.");
                            break;
                        }

                        try
                        {
                            var customTransaction = transactionService.CreateTransaction(
                                sender.Address,
                                recipient.Address,
                                amount,
                                fee,
                                sender
                            );

                            var customAddResult = QueueTransaction(customTransaction);

                            if (!customAddResult.isValid)
                            {
                                Console.WriteLine(
                                    $"Transaction rejected: {customAddResult.errorMessage}");
                                break;
                            }

                            Console.WriteLine("\nTransaction added successfully!");
                            Console.WriteLine($"Transaction ID: {customTransaction.Id}");
                            Console.WriteLine($"Sender: {sender.Name}");
                            Console.WriteLine($"Recipient: {recipient.Name}");
                            Console.WriteLine($"Amount: {amount}");
                            Console.WriteLine($"Fee: {fee}");
                            Console.WriteLine($"Total cost: {amount + fee}");
                            Console.WriteLine($"Pending transactions: {mempool.Count}");

                            try
                            {
                                SaveNodeState();
                                await p2pService.BroadcastTransactionAsync(customTransaction);

                                Console.WriteLine(
                                    $"Transaction broadcast completed. TxId: {customTransaction.Id}"
                                );
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine(
                                    $"Transaction added locally, but P2P sending failed: {ex.Message}"
                                );
                            }
                        }
                        catch (ArgumentException ex)
                        {
                            Console.WriteLine($"Transaction error: {ex.Message}");
                        }

                        break;

                    case "19":
                        lock (blockChainService4.StateLock)
                        {
                            Console.WriteLine("\n========== MINING REWARD ==========");
                            Console.WriteLine($"Mined blocks: {blockChainService4.Chain.Count - 1}");
                            Console.WriteLine($"Current mining reward: {blockChainService4.GetCurrentReward()} coins");
                        }
                        break;
                    case "20":
                        lock (blockChainService4.StateLock)
                        {
                            decimal totalCoins = blockChainService4.GetTotalCoinsCreated();

                            Console.WriteLine("\n===== Mining Statistics =====");
                            Console.WriteLine($"Total coins created: {totalCoins}");
                            Console.WriteLine("=============================");
                        }
                        break;
                    case "21":
                        await p2pService.SyncChainAsync();
                        break;

                    case "22":
                        Console.Write("Enter new wallet name: ");
                        string walletName = (Console.ReadLine() ?? string.Empty).Trim();

                        if (string.IsNullOrWhiteSpace(walletName))
                        {
                            Console.WriteLine("Wallet name cannot be empty.");
                            break;
                        }

                        if (wallets.Any(w => string.Equals(
                                w.Name,
                                walletName,
                                StringComparison.OrdinalIgnoreCase)))
                        {
                            Console.WriteLine("A wallet with this name already exists.");
                            break;
                        }

                        try
                        {
                            Wallet newWallet = walletService.CreateWallet(walletName);
                            lock (blockChainService4.StateLock)
                                wallets.Add(newWallet);

                            Console.WriteLine("Wallet created successfully.");
                            Console.WriteLine($"Name: {newWallet.Name}");
                            Console.WriteLine($"Address: {newWallet.Address}");
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"Wallet creation failed: {ex.Message}");
                        }
                        break;

                    case "23":
                        lock (blockChainService4.StateLock)
                        {
                            mempool.RemoveExpiredTransactions();
                            Console.WriteLine("\n========== AVAILABLE WALLETS ==========");

                            for (int i = 0; i < wallets.Count; i++)
                            {
                                Wallet wallet = wallets[i];
                                decimal confirmedBalance = balanceService.GetBalance(
                                    wallet.Address,
                                    blockChainService4.Chain
                                );

                                decimal reservedFunds = mempool.Pending
                                    .Where(tx => tx.From == wallet.Address && !tx.IsCoinbase)
                                    .Sum(tx => tx.Amount + tx.Fee);

                                Console.WriteLine($"{i + 1}. {wallet.Name}");
                                Console.WriteLine($"   Address: {wallet.Address}");
                                Console.WriteLine($"   Confirmed: {confirmedBalance}");
                                Console.WriteLine($"   Reserved: {reservedFunds}");
                                Console.WriteLine($"   Available: {confirmedBalance - reservedFunds}");
                                Console.WriteLine(wallet.Address == activeWallet.Address
                                    ? "   [ACTIVE]"
                                    : string.Empty);
                            }
                        }
                        Console.Write("\nEnter wallet number to make active (0 to cancel): ");

                        if (!int.TryParse(Console.ReadLine(), out int walletIndex))
                        {
                            Console.WriteLine("Invalid wallet number.");
                            break;
                        }

                        if (walletIndex == 0)
                            break;

                        if (walletIndex < 1 || walletIndex > wallets.Count)
                        {
                            Console.WriteLine("Wallet not found.");
                            break;
                        }

                        lock (blockChainService4.StateLock)
                        {
                            activeWallet = wallets[walletIndex - 1];
                            activeWalletAddress = activeWallet.Address;
                        }
                        Console.WriteLine($"Active wallet changed to: {activeWallet.Name}");
                        break;

                    case "24":
                        mempool.RemoveExpiredTransactions();
                        Console.WriteLine("\n========== TRANSFER FROM ACTIVE WALLET ==========");
                        Console.WriteLine($"Sender: {activeWallet.Name}");
                        Console.WriteLine($"Address: {activeWallet.Address}");

                        Console.Write("Enter recipient address: ");
                        string recipientAddress = (Console.ReadLine() ?? string.Empty).Trim();

                        if (!WalletService.IsValidAddress(recipientAddress))
                        {
                            Console.WriteLine("Invalid recipient address.");
                            break;
                        }

                        recipientAddress = recipientAddress.ToLowerInvariant();
                        if (recipientAddress == activeWallet.Address)
                        {
                            Console.WriteLine("You cannot send funds to the same wallet.");
                            break;
                        }

                        Console.Write("Enter amount: ");
                        if (!decimal.TryParse(Console.ReadLine(), out decimal transferAmount)
                            || transferAmount <= 0)
                        {
                            Console.WriteLine("Invalid amount.");
                            break;
                        }

                        Console.Write("Enter fee: ");
                        if (!decimal.TryParse(Console.ReadLine(), out decimal transferFee)
                            || transferFee < 0)
                        {
                            Console.WriteLine("Invalid fee.");
                            break;
                        }

                        try
                        {
                            Transaction transfer = transactionService.CreateTransaction(
                                activeWallet.Address,
                                recipientAddress,
                                transferAmount,
                                transferFee,
                                activeWallet
                            );

                            var transferResult = QueueTransaction(transfer);

                            if (!transferResult.isValid)
                            {
                                Console.WriteLine($"Transfer rejected: {transferResult.errorMessage}");
                                break;
                            }

                            Console.WriteLine("Transfer added to the mempool.");
                            Console.WriteLine($"Transaction ID: {transfer.Id}");
                            Console.WriteLine($"Total reserved: {transferAmount + transferFee}");
                            lock (blockChainService4.StateLock)
                            {
                                var confirmed = balanceService.GetBalance(activeWallet.Address, blockChainService4.Chain);
                                var reserved = mempool.Pending
                                    .Where(tx => tx.From == activeWallet.Address && !tx.IsCoinbase)
                                    .Sum(tx => tx.Amount + tx.Fee);
                                Console.WriteLine($"Remaining available balance: {confirmed - reserved}");
                            }

                            try
                            {
                                SaveNodeState();
                                await p2pService.BroadcastTransactionAsync(transfer);
                                Console.WriteLine("Transaction broadcast completed.");
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine($"Transaction saved locally, but broadcast failed: {ex.Message}");
                            }
                        }
                        catch (ArgumentException ex)
                        {
                            Console.WriteLine($"Transfer error: {ex.Message}");
                        }
                        break;
                    case "25":
                        Console.WriteLine("\n========== BLOCKCHAIN EXPLORER ==========");

                        Console.Write("Enter transaction ID: ");
                        string searchTransactionId =
                            (Console.ReadLine() ?? string.Empty).Trim();

                        if (string.IsNullOrWhiteSpace(searchTransactionId))
                        {
                            Console.WriteLine("Transaction ID cannot be empty.");
                            break;
                        }

                        Console.Write("Request a proof from peers first? (y/N): ");
                        bool requestPeers = string.Equals(
                            Console.ReadLine()?.Trim(), "y", StringComparison.OrdinalIgnoreCase);

                        try
                        {
                            var result = await p2pService.RequestTransactionProofAsync(
                                searchTransactionId, requestPeers);
                            Console.WriteLine(result.Message);

                            var transaction = result.Data?.Transaction;
                            if (transaction == null)
                                break;

                            Console.WriteLine($"Source: {result.Source}");
                            Console.WriteLine($"ID: {transaction.Id}");
                            Console.WriteLine($"From: {transaction.From}");
                            Console.WriteLine($"To: {transaction.To}");
                            Console.WriteLine($"Amount: {transaction.Amount}");
                            Console.WriteLine($"Fee: {transaction.Fee}");
                            Console.WriteLine($"Timestamp: {transaction.Timestamp:O}");

                            if (result.Data!.BlockIndex == null)
                            {
                                Console.WriteLine("Status: Pending in Mempool");
                                Console.WriteLine("Confirmations: 0");
                                break;
                            }

                            Console.WriteLine($"Status: {(result.Verified ? "Confirmed" : "Unverified")}");
                            Console.WriteLine($"Block index: {result.Data.BlockIndex}");
                            Console.WriteLine($"Block hash: {result.Data.BlockHash}");
                            Console.WriteLine($"Confirmations: {result.Confirmations?.ToString() ?? "unknown"}");

                            if (result.MerkleRoot != null)
                                Console.WriteLine($"Local Merkle Root: {result.MerkleRoot}");

                            foreach (var step in result.Data.Proof ?? [])
                                Console.WriteLine($"Sibling: {step.Hash}, Position: {(step.IsLeft ? "Left" : "Right")}");

                            Console.WriteLine($"Merkle Proof: {(result.Verified ? "VALID" : "UNVERIFIED")}");
                        }
                        catch (Exception ex)
                        {
                            Console.WriteLine($"Explorer error: {ex.Message}");
                        }

                        break;

                        case "26":
                        {
                            if (concertOrders.Count > 0)
                            {
                                Console.WriteLine("Concert orders have already been created.");
                                break;
                            }

                            Console.WriteLine("\n========== CONCERT TICKET ORDERS ==========");

                            Console.Write("Enter ticket office wallet address: ");
                            string ticketOfficeAddress =
                                (Console.ReadLine() ?? string.Empty).Trim();

                            if (!WalletService.IsValidAddress(ticketOfficeAddress))
                            {
                                Console.WriteLine("Invalid ticket office address.");
                                break;
                            }

                            Console.Write("Enter ticket price: ");

                            if (!decimal.TryParse(Console.ReadLine(), out decimal ticketPrice)
                                || ticketPrice <= 0)
                            {
                                Console.WriteLine("Invalid ticket price.");
                                break;
                            }

                            Console.Write("Enter transaction fee: ");

                            if (!decimal.TryParse(Console.ReadLine(), out decimal ticketFee)
                                || ticketFee < 0)
                            {
                                Console.WriteLine("Invalid transaction fee.");
                                break;
                            }

                            var createdOrders = new List<ConcertOrder>();

                            bool creationFailed = false;

                            for (int i = 1; i <= 2; i++)
                            {
                                Console.WriteLine($"\nSelect payer for order #{i}:");

                                for (int j = 0; j < wallets.Count; j++)
                                {
                                    Console.WriteLine($"{j + 1}. {wallets[j].Name}");
                                }

                                if (!int.TryParse(Console.ReadLine(), out int payerIndex)
                                    || payerIndex < 1
                                    || payerIndex > wallets.Count)
                                {
                                    Console.WriteLine("Invalid wallet number.");
                                    creationFailed = true;
                                    break;
                                }

                                Wallet payer = wallets[payerIndex - 1];

                                if (payer.Address == ticketOfficeAddress)
                                {
                                    Console.WriteLine("Payer and ticket office must be different.");
                                    creationFailed = true;
                                    break;
                                }

                                try
                                {
                                    Transaction payment = transactionService.CreateTransaction(
                                        payer.Address,
                                        ticketOfficeAddress,
                                        ticketPrice,
                                        ticketFee,
                                        payer
                                    );

                                    createdOrders.Add(new ConcertOrder
                                    {
                                        OrderNumber = i,
                                        Price = ticketPrice,
                                        PaymentTransaction = payment,
                                        SubmittedToMempool = false,
                                        TicketNumber = null
                                    });
                                }
                                catch (Exception ex)
                                {
                                    Console.WriteLine($"Order creation failed: {ex.Message}");
                                    creationFailed = true;
                                    break;
                                }
                            }

                            if (creationFailed || createdOrders.Count != 2)
                            {
                                Console.WriteLine("Orders were not created.");
                                break;
                            }

                            var firstPaymentResult = mempool.AddTransaction(
                                createdOrders[0].PaymentTransaction,
                                blockChainService4.Chain
                            );

                            if (!firstPaymentResult.isValid)
                            {
                                Console.WriteLine(
                                    $"First payment rejected: {firstPaymentResult.errorMessage}"
                                );
                                break;
                            }

                            createdOrders[0].SubmittedToMempool = true;

                            concertOrders.AddRange(createdOrders);

                            try
                            {
                                await p2pService.BroadcastTransactionAsync(
                                    createdOrders[0].PaymentTransaction
                                );
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine($"P2P broadcast failed: {ex.Message}");
                            }

                            Console.WriteLine("\nTwo orders created successfully.");

                            foreach (var order in concertOrders)
                            {
                                Console.WriteLine($"\nOrder #{order.OrderNumber}");
                                Console.WriteLine($"Price: {order.Price}");
                                Console.WriteLine(
                                    $"Payment ID: {order.PaymentTransaction.Id}"
                                );

                                Console.WriteLine(order.SubmittedToMempool
                                    ? "Payment added to Mempool."
                                    : "Payment prepared, not yet submitted.");
                            }

                            Console.WriteLine(
                                "\nMine a block to confirm the first payment."
                            );

                        break;

                            
                        }
                        case "27":
                            {
                            if (concertOrders.Count != 2)
                            {
                                Console.WriteLine("Create concert orders first.");
                                break;
                            }

                            var secondOrder = concertOrders[1];

                            if (secondOrder.SubmittedToMempool)
                            {
                                Console.WriteLine("Second payment is already in Mempool.");
                                break;
                            }

                            var result = mempool.AddTransaction(
                                secondOrder.PaymentTransaction,
                                blockChainService4.Chain
                            );

                            if (!result.isValid)
                            {
                                Console.WriteLine(
                                    $"Second payment rejected: {result.errorMessage}"
                                );
                                break;
                            }

                            secondOrder.SubmittedToMempool = true;

                            Console.WriteLine("Second payment added to Mempool.");
                            Console.WriteLine(
                                $"Transaction ID: {secondOrder.PaymentTransaction.Id}"
                            );

                            try
                            {
                                await p2pService.BroadcastTransactionAsync(
                                    secondOrder.PaymentTransaction
                                );
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine($"P2P broadcast failed: {ex.Message}");
                            }

                            break;
                        }
                        case "28":
                        {
                            if (concertOrders.Count == 0)
                            {
                                Console.WriteLine("No concert orders found.");
                                break;
                            }

                            Console.WriteLine("\n========== CONCERT ORDER STATUS ==========");

                            foreach (var order in concertOrders)
                            {
                                string txId = order.PaymentTransaction.Id;

                                bool isConfirmed =
                                    blockChainService4.VerifyTransactionInChain(txId);

                                bool isPending = mempool.Pending.Any(
                                    tx => tx.Id == txId
                                );

                                Console.WriteLine($"\nOrder #{order.OrderNumber}");
                                Console.WriteLine($"Price: {order.Price}");
                                Console.WriteLine($"Payment ID: {txId}");

                                if (isConfirmed)
                                {
                                    if (string.IsNullOrEmpty(order.TicketNumber))
                                    {
                                        order.TicketNumber =
                                            $"TICKET-{nextTicketNumber:D4}";

                                        nextTicketNumber++;
                                    }

                                    Console.WriteLine("Status: Оплачено");
                                    Console.WriteLine($"Ticket number: {order.TicketNumber}");
                                }
                                else if (isPending)
                                {
                                    Console.WriteLine("Status: Очікує підтвердження");
                                    Console.WriteLine("Ticket number: Not issued");
                                }
                                else
                                {
                                    Console.WriteLine("Status: Платіж ще не знайдено");
                                    Console.WriteLine("Ticket number: Not issued");
                                }
                            }

                            Console.WriteLine("\n==========================================");

                            break;
                        }
                        case "29":
                        {
                            Console.Write("Enter block index: ");

                            if (!int.TryParse(Console.ReadLine(), out int selectedBlockIndex))
                            {
                                Console.WriteLine("Invalid block index.");
                                break;
                            }

                            var selectedBlock =
                                blockChainService4.GetBlockByIndex(selectedBlockIndex);

                            if (selectedBlock == null)
                            {
                                Console.WriteLine("Block not found.");
                                break;
                            }

                            var merkleService = new MerkleService();

                            var treeLevels = merkleService.GetTreeLevels(
                                selectedBlock.Transactions
                            );

                            Console.WriteLine($"\nMERKLE TREE - BLOCK #{selectedBlock.Index}");

                            for (int levelIndex = 0;
                                levelIndex < treeLevels.Count;
                                levelIndex++)
                            {
                                Console.WriteLine($"\nLevel {levelIndex}:");

                                foreach (var hash in treeLevels[levelIndex])
                                {
                                    Console.WriteLine(hash);
                                }
                            }

                            Console.WriteLine("\nTRANSACTION PROOFS:");

                            for (int i = 0; i < selectedBlock.Transactions.Count; i++)
                            {
                                var transaction = selectedBlock.Transactions[i];

                                var proof = merkleService.GenerateProof(
                                    selectedBlock.Transactions,
                                    i
                                );

                                bool verified = merkleService.VerifyProof(
                                    transaction,
                                    proof,
                                    selectedBlock.MerkleRoot
                                );

                                Console.WriteLine($"\nTransaction ID: {transaction.Id}");
                                Console.WriteLine($"Proof length: {proof.Count}");
                                Console.WriteLine($"Verification: {(verified ? "VALID" : "INVALID")}");
                            }

                            Console.WriteLine($"\nMerkle Root: {selectedBlock.MerkleRoot}");

                            break;
                        }

                }

                SaveNodeState();
            }
        }

        static bool TryReadPort(out int port)
        {
            return int.TryParse(Console.ReadLine(), out port) && port is >= 1 and <= 65535;
        }

        static Wallet? SelectWallet(
            string? choice,
            Wallet alicewallet,
            Wallet bobwallet,
            Wallet charliewallet)
        {
            switch (choice)
            {
                case "1":
                    return alicewallet;
                case "2":
                    return bobwallet;
                case "3":
                    return charliewallet;
                default:
                    return null;
            }
        }

        static async Task CompareMining()
        {
            int difficulty = 5;

            var normalBlockchain = new BlockChain(difficulty);
            var parallelBlockchain = new BlockChain(difficulty);

            var emptyTransactions = new List<Transaction>();

            Console.WriteLine("\n========== NORMAL ASYNC MINING ==========");

            await normalBlockchain.AddBlockAsync(
                emptyTransactions,
                "Benchmark",
                "BenchmarkWallet",
                emptyTransactions
            );

            var normalBlock = normalBlockchain.Chain[
                normalBlockchain.Chain.Count - 1
            ];

            decimal normalTime = normalBlock.MiningDuration;

            Console.WriteLine($"Difficulty: {difficulty}");
            Console.WriteLine($"Mining time: {normalTime} seconds");
            Console.WriteLine($"Nonce: {normalBlock.Nonce}");
            Console.WriteLine($"Hash: {normalBlock.Hash}");

            Console.WriteLine("\n========== PARALLEL MINING ==========");

            await parallelBlockchain.AddBlockParallelAsync(
                emptyTransactions,
                "Benchmark",
                "BenchmarkWallet",
                emptyTransactions
            );

            var parallelBlock = parallelBlockchain.Chain[
                parallelBlockchain.Chain.Count - 1
            ];

            decimal parallelTime = parallelBlock.MiningDuration;

            Console.WriteLine($"Difficulty: {difficulty}");
            Console.WriteLine($"Threads: {Environment.ProcessorCount}");
            Console.WriteLine($"Mining time: {parallelTime} seconds");
            Console.WriteLine($"Nonce: {parallelBlock.Nonce}");
            Console.WriteLine($"Hash: {parallelBlock.Hash}");

            Console.WriteLine("\n========== COMPARISON ==========");

            if (parallelTime <= 0 || normalTime <= 0)
            {
                Console.WriteLine("Mining time is below the timer resolution.");
            }
            else if (parallelTime < normalTime)
            {
                Console.WriteLine(
                    $"Parallel mining is faster. Speedup: {normalTime / parallelTime:F2}x"
                );
            }
            else if (parallelTime > normalTime)
            {
                Console.WriteLine("Parallel mining is slower.");
            }
            else
            {
                Console.WriteLine("Both methods have the same execution time.");
            }
        }

        static void TestTransactionSignature(
            TransactionService transactionService,
            Wallet alicewallet,
            Wallet bobwallet,
            Wallet charliewallet)
        {
            Console.WriteLine("\n========== SIGNATURE VALIDATION TEST ==========");

            var transaction = transactionService.CreateTransaction(
                bobwallet.Address,
                charliewallet.Address,
                10,
                1,
                bobwallet
            );

            Console.WriteLine("\n1. Original transaction:");

            var result = transactionService.ValidateTransaction(transaction);

            Console.WriteLine($"Valid: {result.isValid}");
            Console.WriteLine($"Message: {result.errorMessage}");

            Console.WriteLine("\n2. Change transaction amount:");

            transaction.Amount = 100;

            result = transactionService.ValidateTransaction(transaction);

            Console.WriteLine($"Valid: {result.isValid}");
            Console.WriteLine($"Message: {result.errorMessage}");
        }



        class ConcertOrder
        {
            public int OrderNumber { get; set; }
            public decimal Price { get; set; }
            public Transaction PaymentTransaction { get; set; }
            public bool SubmittedToMempool { get; set; }
            public string TicketNumber { get; set; }
        }

    }
}
