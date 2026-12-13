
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
            if (!int.TryParse(Console.ReadLine(), out int port))
            {
                Console.WriteLine("Invalid port.");
                return;
            }

            string peerIp =  "127.0.0.1";

            Console.Write("Enter peer port: ");
            if (!int.TryParse(Console.ReadLine(), out int otherPort))
            {
                Console.WriteLine("Invalid peer port.");
                return;
            }

            var displayService = new DisplayService();
            var blockChainService4 = new BlockChain();

            var transactionService = new TransactionService();
            var mempool = new Mempool(transactionService);
            var walletService = new WalletService();
            var balanceService = new BalanceService();

            var p2pService = new P2pService(
                blockChainService4,
                port,
                mempool
            );

            p2pService.AddPeer(peerIp, otherPort);

            p2pService.StartListening();

            Console.WriteLine($"P2P node started on port {port}.");
            Console.WriteLine($"Peer: {peerIp}:{otherPort}");

            // Create wallets.
            var bobwallet = walletService.CreateWallet("Bob");
            var alicewallet = walletService.CreateWallet("Alice");
            var charliewallet = walletService.CreateWallet("Charlie");

            Console.WriteLine("Wallets created:");
            Console.WriteLine($"Alice: {alicewallet.Address}");
            Console.WriteLine($"Bob: {bobwallet.Address}");
            Console.WriteLine($"Charlie: {charliewallet.Address}");

            while (true)
            {
                Console.WriteLine("\nSelect an option:");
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
                Console.WriteLine("13. Modify Second Block (Security Test)");
                Console.WriteLine("14. Exit");
                Console.WriteLine("15. Run Blockchain Audit");
                Console.WriteLine("16. TEMPORARY: Run Audit Tampering Test");
                Console.WriteLine("17. Test Forged Transaction");
                Console.WriteLine("18. Economy Audit");
                Console.WriteLine("19. Create Custom Transaction");
                Console.WriteLine("20. Check Current Mining Reward");
                Console.WriteLine("21. Mining Statistics");

                var enter = Console.ReadLine();

                switch (enter)
                {
                    case "1":
                        try
                        {
                            Console.WriteLine("\nSelect miner:");
                            Console.WriteLine("1. Alice");
                            Console.WriteLine("2. Bob");
                            Console.WriteLine("3. Charlie");

                            Wallet miner = SelectWallet(
                                Console.ReadLine(),
                                alicewallet,
                                bobwallet,
                                charliewallet
                            );

                            if (miner == null)
                            {
                                Console.WriteLine("Invalid miner.");
                                break;
                            }

                            mempool.RemoveExpiredTransactions();
                            blockChainService4.AddBlock(
                                mempool,
                                miner.Name,
                                miner.Address
                            );

                            var newBlock = blockChainService4.Chain[
                                blockChainService4.Chain.Count - 1
                            ];

                            await p2pService.SendBroadcastAsync("Block", newBlock);

                            Console.WriteLine(
                                $"Block #{newBlock.Index} mined by {miner.Name} and sent to peer."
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

                            var addResult = mempool.AddTransaction(
                                transaction,
                                blockChainService4.Chain
                            );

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
                        displayService.DisplayChain(blockChainService4);
                        break;

                    
                    case "4":
                        mempool.RemoveExpiredTransactions();

                        Console.WriteLine("\n========== MEMPOOL ==========");

                        foreach (var transaction in mempool.Pending)
                        {
                            TimeSpan waitingTime = mempool.GetWaitingTime(transaction);

                            Console.WriteLine(
                                $"From: {transaction.From}, " +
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
                        break;

                    case "6":
                        try
                        {
                            for (int i = 0; i < 20; i++)
                            {   
                                mempool.RemoveExpiredTransactions();
                                blockChainService4.AddBlock(
                                    mempool,
                                    "Bob",
                                    bobwallet.Address
                                );

                                var minedBlock = blockChainService4.Chain[
                                    blockChainService4.Chain.Count - 1
                                ];

                                Console.WriteLine($"Block #{minedBlock.Index} mined.");

                                try
                                {
                                    await p2pService.SendBroadcastAsync("Block", minedBlock);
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
                        Console.WriteLine("\n========== WALLET BALANCES ==========");
                        Console.WriteLine($"Bob: {balanceService.GetBalance(bobwallet.Address, blockChainService4.Chain)}");
                        Console.WriteLine($"Alice: {balanceService.GetBalance(alicewallet.Address, blockChainService4.Chain)}");
                        Console.WriteLine($"Charlie: {balanceService.GetBalance(charliewallet.Address, blockChainService4.Chain)}");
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
                                if (i % 3 == 0)
                                {
                                    blockChainService4.AddBlock("Event System", events[i]);
                                }
                                else if (i % 3 == 1)
                                {
                                    await blockChainService4.AddBlockAsync("Event System", events[i]);
                                }
                                else
                                {
                                    await blockChainService4.AddBlockParallelAsync("Event System", events[i]);
                                }

                                var eventBlock = blockChainService4.Chain[
                                    blockChainService4.Chain.Count - 1
                                ];

                                await p2pService.SendBlockAsync(
                                    eventBlock,
                                    peerIp,
                                    otherPort
                                );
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
                            var foundBlock = blockChainService4.GetBlockByIndex(blockIndex);

                            if (foundBlock != null)
                                displayService.DisplayBlock(foundBlock);
                            else
                                Console.WriteLine("Block not found.");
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
                        break;

                    case "13":
                        if (!blockChainService4.TamperWithSecondBlock())
                        {
                            Console.WriteLine("The second block does not exist yet. Add a block first.");
                            break;
                        }

                        Console.WriteLine("The second block data was modified without recalculating its hash.");

                        var tamperValidation = blockChainService4.ValidateChainDetailed();

                        Console.WriteLine($"Blockchain is valid: {tamperValidation.IsValid}");
                        Console.WriteLine($"First invalid block: {tamperValidation.InvalidBlockIndex}");
                        Console.WriteLine($"Reason: {tamperValidation.ErrorMessage}");
                        break;

                    case "14":
                        return;

                    case "15":
                        blockChainService4.AuditBlockchain(
                            alicewallet,
                            bobwallet,
                            charliewallet
                        );
                        break;

                    case "16":
                        try
                        {
                            if (mempool.Count > 0)
                            {
                                Console.WriteLine(
                                    "Please mine pending transactions before running this test.");
                                break;
                            }

                            if (balanceService.GetBalance(
                                    bobwallet.Address,
                                    blockChainService4.Chain) < 1)
                            {
                                blockChainService4.AddBlock(
                                    mempool,
                                    "Bob",
                                    bobwallet.Address
                                );

                                Console.WriteLine("Coinbase reward created for Bob.");
                            }

                            var testTransaction = transactionService.CreateTransaction(
                                bobwallet.Address,
                                charliewallet.Address,
                                1,
                                bobwallet
                            );

                            var addResult = mempool.AddTransaction(
                                testTransaction,
                                blockChainService4.Chain
                            );

                            if (!addResult.isValid)
                            {
                                Console.WriteLine(
                                    $"Transaction error: {addResult.errorMessage}");
                                break;
                            }

                            blockChainService4.AddBlock(
                                mempool,
                                "Bob",
                                bobwallet.Address
                            );

                            Console.WriteLine(
                                $"Transaction added to block. ID: {testTransaction.Id}");

                            var result =
                                blockChainService4.TamperTransactionAmountForAudit(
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

                            Console.WriteLine("\nRunning Blockchain Audit...");

                            blockChainService4.AuditBlockchain(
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

                    case "17":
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

                        var forgedAddResult = mempool.AddTransaction(
                            forgedTransaction,
                            blockChainService4.Chain
                        );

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

                        blockChainService4.AuditBlockchain(
                            alicewallet,
                            bobwallet,
                            charliewallet
                        );

                        Console.WriteLine("\nSecurity test completed.");
                        break;

                    case "18":
                        blockChainService4.EconomyAudit(
                            alicewallet,
                            bobwallet,
                            charliewallet
                        );
                        break;
                            
                    case "19":
                        Console.WriteLine("\n========== CREATE CUSTOM TRANSACTION ==========");

                        Console.WriteLine("Select sender:");
                        Console.WriteLine("1. Alice");
                        Console.WriteLine("2. Bob");
                        Console.WriteLine("3. Charlie");

                        Wallet sender = SelectWallet(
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

                        Wallet recipient = SelectWallet(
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

                            var customAddResult = mempool.AddTransaction(
                                customTransaction,
                                blockChainService4.Chain
                            );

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

                    case "20":
                        Console.WriteLine("\n========== MINING REWARD ==========");
                        Console.WriteLine($"Mined blocks: {blockChainService4.Chain.Count - 1}");
                        Console.WriteLine($"Current mining reward: {blockChainService4.GetCurrentReward()} coins");
                        break;
                    case "21":
                        decimal totalCoins = blockChainService4.GetTotalCoinsCreated();

                        Console.WriteLine("\n===== Mining Statistics =====");
                        Console.WriteLine($"Total coins created: {totalCoins}");
                        Console.WriteLine("=============================");

                        break;
                }

            }
        }

        static Wallet SelectWallet(
            string choice,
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

            if (parallelTime < normalTime)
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
    }
}
