
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Text;
using System.Numerics;

namespace BlockChainP33
{
    public class BlockChain
    {
        private readonly decimal _miningReward = 10;

        // Максимальна кількість звичайних транзакцій в одному блоці.
        // Винагорода майнеру додається окремо.
        private const int MaxTransactionsPerBlock = 5;
        private readonly decimal _targetBlockTime = 1;
        private readonly int _adjustEveryNBlocks = 1;

        public List<Block> Chain { get; set; }

        private readonly HashingService _hashingService;
        private readonly MiningService _miningService;
        private readonly MerkleService _merkleService;
        private readonly TransactionService _transactionService = new TransactionService();
        private readonly object _chainLock = new object();

        // Старе пряме поле BalanceService більше не потрібне в BlockChain:
        // перевірка балансу централізована в TransactionService.ValidateBalance().
        // Поле залишено закоментованим як позначення попередньої реалізації.
        // private readonly BalanceService _balanceService = new BalanceService();

        // Складність майнінгу
        public int _difficulty { get; private set; } = 5;

        public BlockChain() : this(5)
        {
        }

        public BlockChain(int difficulty)
        {
            Chain = new List<Block>();

            _difficulty = Math.Max(1, difficulty);

            _hashingService = new HashingService();
            _miningService = new MiningService(_hashingService);
            _merkleService = new MerkleService();

            AddGenesisBlock();
        }

        // Returns the mining reward after applying one halving every five blocks.
        public decimal GetCurrentReward()
        {
            int minedBlocks = Chain.Count - 1; // Exclude the genesis block.
            int halvingCount = minedBlocks / 5;

            decimal currentReward = _miningReward;

            for (int i = 0; i < halvingCount; i++)
            {
                currentReward /= 2m;
            }

            return currentReward;
        }

        // Створення генезис-блоку
        private void AddGenesisBlock()
        {
            var genesisBlock = new Block
            {
                Index = 0,
                // A fixed timestamp makes the genesis block identical on every node.
                TimeStamp = DateTime.UnixEpoch,
                Data = "Genesis Block",
                Author = "System",
                PrevHash = "0",
                Transactions = new List<Transaction>(),
                Difficulty = _difficulty,

                // Генезис-блок не містить транзакцій.
                MerkleRoot = _merkleService.ComputeMerkleRoot(
                    new List<Transaction>())
            };

            _miningService.MineBlockAsync(genesisBlock, _difficulty)
                .GetAwaiter().GetResult();

            Chain.Add(genesisBlock);
        }

        /*
        // Окрема перевірка транзакцій з попереднього етапу.
        // Закоментована, оскільки CreateNewBlock() використовує ValidateBalance(),
        // а цей метод уже викликає ValidateTransaction() і перевіряє підпис.
        // Залишена в коді як навчальний приклад окремої перевірки транзакцій.
        private void ValidateTransactions(List<Transaction> transactions)
        {
            foreach (var tx in transactions)
            {
                var validationResult = _transactionService.ValidateTransaction(tx);

                if (!validationResult.isValid)
                {
                    throw new ArgumentException(
                        $"Invalid transaction: {validationResult.errorMessage}");
                }
            }
        }
        */

        // Створення нового блоку
        // Створення блоку з перевіркою транзакцій та винагородою майнеру
        private Block CreateNewBlock(
            List<Transaction> transactions,
            string author,
            string minerAddress,
            List<Transaction> mempool)
        {
            // Validate transactions in order. Only previously accepted pending
            // transactions reduce the sender's available balance. This avoids
            // subtracting the current transaction from the balance twice.
            var acceptedTransactions = new List<Transaction>();

            foreach (var tx in transactions)
            {
                var balanceCheck = _transactionService.ValidateBalance(
                    tx, Chain, acceptedTransactions);

                if (!balanceCheck.isValid)
                    throw new ArgumentException(balanceCheck.errorMessage);

                acceptedTransactions.Add(tx);
            }

            // Використовуємо лише перевірені транзакції.
            var transactionCopy = new List<Transaction>(acceptedTransactions);

            // Обчислюємо загальну суму комісій.
            decimal totalFee = acceptedTransactions.Sum(tx => tx.Fee);

            // Додаємо комісії до винагороди майнеру.
            var coinbaseTransaction = Transaction.CreateCoinbaseTransaction(
                minerAddress,
                GetCurrentReward() + totalFee);

            transactionCopy.Insert(0, coinbaseTransaction);

            // Обчислюємо корінь дерева Меркла після додавання Coinbase.
            var merkleRoot = _merkleService.ComputeMerkleRoot(transactionCopy);

            var lastBlock = Chain[Chain.Count - 1];

            return new Block
            {
                Index = lastBlock.Index + 1,
                TimeStamp = DateTime.UtcNow,
                Data = "Block with transactions",
                Transactions = transactionCopy,
                Author = author,
                PrevHash = lastBlock.Hash,
                Difficulty = _difficulty,
                MerkleRoot = merkleRoot
            };
        }

        // Синхронне додавання блоку
        public void AddBlock(
            List<Transaction> transactions,
            string author,
            string minerAddress,
            List<Transaction> mempool)
        {
            var newBlock = CreateNewBlock(
                transactions, author, minerAddress, mempool);

            _miningService.MineBlockAsync(newBlock, _difficulty)
                .GetAwaiter().GetResult();

            Chain.Add(newBlock);
            AdjustDifficulty();
        }

        // Асинхронне додавання блоку з однопотоковим майнінгом
        public async Task AddBlockAsync(
            List<Transaction> transactions,
            string author,
            string minerAddress,
            List<Transaction> mempool)
        {
            var newBlock = CreateNewBlock(
                transactions, author, minerAddress, mempool);

            await _miningService.MineBlockAsync(newBlock, _difficulty);

            Chain.Add(newBlock);
            AdjustDifficulty();
        }

        // Асинхронне додавання блоку з багатопотоковим майнінгом
        public async Task AddBlockParallelAsync(
            List<Transaction> transactions,
            string author,
            string minerAddress,
            List<Transaction> mempool)
        {
            var newBlock = CreateNewBlock(
                transactions, author, minerAddress, mempool);

            await _miningService.MineBlockParallelAsync(newBlock, _difficulty);

            Chain.Add(newBlock);
            AdjustDifficulty();
        }

        // Mines a block from the mempool and returns it for P2P broadcasting.
        public Block MineBlock(Mempool mempool, string author, string minerAddress)
        {
            if (mempool == null)
                throw new ArgumentNullException(nameof(mempool));

            lock (_chainLock)
            {
                var pending = mempool.SelectTransactionsFairly(MaxTransactionsPerBlock);
                var newBlock = CreateNewBlock(
                    pending, author, minerAddress, new List<Transaction>());

                _miningService.MineBlockAsync(newBlock, _difficulty)
                    .GetAwaiter().GetResult();

                Chain.Add(newBlock);
                AdjustDifficulty();
                mempool.RemoveTransactions(pending);

                return newBlock;
            }
        }

        // Створення блоку історії подій.
        // Цей метод спільний для трьох варіантів майнінгу.
        private Block CreateEventBlock(string author, string eventData)
        {
            if (string.IsNullOrWhiteSpace(eventData))
                throw new ArgumentException("Event data cannot be empty.", nameof(eventData));

            var lastBlock = Chain[Chain.Count - 1];

            return new Block
            {
                Index = lastBlock.Index + 1,
                TimeStamp = DateTime.UtcNow,
                Data = eventData,
                Author = author,
                PrevHash = lastBlock.Hash,
                Transactions = new List<Transaction>(),
                Difficulty = _difficulty,

                // Блок-подія не містить транзакцій.
                MerkleRoot = _merkleService.ComputeMerkleRoot(
                    new List<Transaction>())
            };
        }

        // Синхронне додавання блоку-події.
        public void AddBlock(string author, string eventData)
        {
            var newBlock = CreateEventBlock(author, eventData);

            _miningService.MineBlockAsync(newBlock, _difficulty)
                .GetAwaiter().GetResult();

            Chain.Add(newBlock);
            AdjustDifficulty();
        }

        // Асинхронне додавання блоку-події з однопотоковим майнінгом.
        public async Task AddBlockAsync(string author, string eventData)
        {
            var newBlock = CreateEventBlock(author, eventData);

            await _miningService.MineBlockAsync(newBlock, _difficulty);

            Chain.Add(newBlock);
            AdjustDifficulty();
        }

        // Асинхронне додавання блоку-події з багатопотоковим майнінгом.
        public async Task AddBlockParallelAsync(string author, string eventData)
        {
            var newBlock = CreateEventBlock(author, eventData);

            await _miningService.MineBlockParallelAsync(newBlock, _difficulty);

            Chain.Add(newBlock);
            AdjustDifficulty();
        }

        // Синхронне додавання блоку з використанням мемпулу.
        // Транзакції видаляються лише після успішного майнінгу.
        public void AddBlock(Mempool mempool, string author, string minerAddress)
        {
            var pending = mempool.SelectTransactionsFairly(MaxTransactionsPerBlock);

            AddBlock(pending, author, minerAddress, new List<Transaction>());

            mempool.RemoveTransactions(pending);
        }

        // Асинхронне додавання блоку з використанням мемпулу.
        // Використовується однопотоковий майнінг.
        public async Task AddBlockAsync(
            Mempool mempool,
            string author,
            string minerAddress)
        {
            var pending = mempool.SelectTransactionsFairly(MaxTransactionsPerBlock);

            await AddBlockAsync(
                pending, author, minerAddress, new List<Transaction>());

            mempool.RemoveTransactions(pending);
        }

        // Асинхронне додавання блоку з використанням мемпулу.
        // Використовується багатопотоковий майнінг.
        public async Task AddBlockParallelAsync(
            Mempool mempool,
            string author,
            string minerAddress)
        {
            var pending = mempool.SelectTransactionsFairly(MaxTransactionsPerBlock);

            await AddBlockParallelAsync(
                pending, author, minerAddress, new List<Transaction>());

            mempool.RemoveTransactions(pending);
        }

        // Validates a block received from another P2P node.
        private (bool IsValid, string ErrorMessage) ValidateBlock(Block block)
        {
            if (block == null)
                return (false, "Block cannot be null.");

            if (block.Transactions == null)
                return (false, "Block transactions cannot be null.");

            if (block.Transactions.Any(tx => tx == null))
                return (false, "Block contains a null transaction.");

            if (string.IsNullOrWhiteSpace(block.Author) ||
                string.IsNullOrWhiteSpace(block.Data))
                return (false, "Block author and data must not be empty.");

            if (Chain == null || Chain.Count == 0)
                return (false, "Local blockchain is not initialized.");

            var lastBlock = Chain[Chain.Count - 1];

            if (block.Index != lastBlock.Index + 1)
                return (false, "Block index is invalid.");

            if (block.PrevHash != lastBlock.Hash)
                return (false, "Previous hash does not match the latest local block.");

            if (block.Difficulty != _difficulty)
                return (false, "Block difficulty does not match the expected network difficulty.");

            if (block.Difficulty < 1 || block.Difficulty > 64)
                return (false, "Block difficulty is outside the supported range.");

            if (string.IsNullOrWhiteSpace(block.Hash) ||
                block.Hash != _hashingService.ComputeBlockHash(block))
                return (false, "Block hash does not match its data.");

            if (!block.Hash.StartsWith(
                new string('0', block.Difficulty), StringComparison.Ordinal))
                return (false, "Block does not satisfy Proof of Work.");

            if (block.MerkleRoot != _merkleService.ComputeMerkleRoot(block.Transactions))
                return (false, "Merkle Root does not match block transactions.");

            // Event blocks are valid without transactions or a Coinbase transaction.
            if (block.Transactions.Count == 0)
                return (true, string.Empty);

            var coinbaseTransactions = block.Transactions
                .Where(tx => tx.IsCoinbase)
                .ToList();

            if (coinbaseTransactions.Count != 1 ||
                !block.Transactions[0].IsCoinbase)
                return (false, "A transaction block must contain exactly one Coinbase transaction at position zero.");

            var coinbase = block.Transactions[0];

            if (string.IsNullOrWhiteSpace(coinbase.Id) ||
                string.IsNullOrWhiteSpace(coinbase.To) ||
                coinbase.From != "COINBASE" ||
                coinbase.Fee != 0 ||
                coinbase.Signature != string.Empty ||
                coinbase.PublicKey == null ||
                coinbase.PublicKey.Length != 0)
                return (false, "Coinbase transaction data is invalid.");

            var regularTransactions = block.Transactions.Skip(1).ToList();

            if (regularTransactions.Count > MaxTransactionsPerBlock)
                return (false, "Block contains more regular transactions than allowed.");

            var acceptedTransactions = new List<Transaction>();
            var knownIds = new HashSet<string>(StringComparer.Ordinal);

            foreach (var existingBlock in Chain)
            {
                foreach (var existingTransaction in existingBlock.Transactions)
                {
                    if (existingTransaction != null)
                        knownIds.Add(existingTransaction.Id);
                }
            }

            decimal totalFees = 0;

            foreach (var tx in regularTransactions)
            {
                if (tx == null)
                    return (false, "Block contains a null transaction.");

                if (tx.IsCoinbase)
                    return (false, "Coinbase transaction must only appear at position zero.");

                if (string.IsNullOrWhiteSpace(tx.Id) || !knownIds.Add(tx.Id))
                    return (false, "Transaction ID is empty or already exists in the blockchain.");

                var balanceResult = _transactionService.ValidateBalance(
                    tx, Chain, acceptedTransactions);

                if (!balanceResult.isValid)
                    return (false, $"Invalid transaction: {balanceResult.errorMessage}");

                acceptedTransactions.Add(tx);
                totalFees += tx.Fee;
            }

            decimal expectedReward = GetCurrentReward() + totalFees;

            if (coinbase.Amount != expectedReward)
                return (false, $"Invalid Coinbase amount. Expected {expectedReward}, received {coinbase.Amount}.");

            var coinbaseValidation = _transactionService.ValidateTransaction(coinbase);

            if (!coinbaseValidation.isValid)
                return (false, $"Invalid Coinbase transaction: {coinbaseValidation.errorMessage}");

            return (true, string.Empty);
        }

        // Adds a received block only when all block and transaction checks pass.
        public bool TryAddBlock(Block block)
        {
            return TryAddBlock(block, out _);
        }

        public bool TryAddBlock(Block block, out string errorMessage)
        {
            lock (_chainLock)
            {
                var validation = ValidateBlock(block);

                if (!validation.IsValid)
                {
                    errorMessage = validation.ErrorMessage;
                    return false;
                }

                Chain.Add(block);
                AdjustDifficulty();
                errorMessage = string.Empty;
                return true;
            }
        }

        public bool TryReplaceChain(List<Block> newChain)
        {
            return TryReplaceChain(newChain, null);
        }

        public bool TryReplaceChain(List<Block> newChain, Mempool? mempool)
        {
            if (newChain == null || newChain.Count <= Chain.Count)
                return false;

            var myChainWork = GetChainWork(Chain);
            var newChainWork = GetChainWork(newChain);

            if (newChainWork <= myChainWork)
                return false;

            var transactions = newChain.SelectMany(b => b.Transactions)
                .Where(t => !t.IsCoinbase)
                .ToList();

            if (mempool != null)
            {
                transactions = mempool.Pending
                    .Concat(transactions)
                    .DistinctBy(t => t.Id)
                    .ToList();
            }

            Chain = new List<Block>(newChain);

            if (mempool != null)
            {
                mempool.RemoveTransactions(mempool.Pending.ToList());
                foreach (var item in transactions)
                {
                    mempool.AddTransaction(item, Chain);
                }
            }

            return true;
        }
        // Детальна перевірка потрібна для визначення першого пошкодженого блоку.
        // IsChainValid() залишається як сумісний bool-метод.
        public (bool IsValid, int? InvalidBlockIndex, string ErrorMessage)
            ValidateChainDetailed()
        {
            for (int i = 0; i < Chain.Count; i++)
            {
                var currentBlock = Chain[i];

                // Перевірка кореня дерева Меркла.
                // Виконується до перевірки Hash, щоб можна було визначити
                // саме невідповідність транзакцій кореню Меркла.
                if (currentBlock.MerkleRoot !=
                    _merkleService.ComputeMerkleRoot(currentBlock.Transactions))
                {
                    return (false, currentBlock.Index,
                        "Merkle Root does not match block transactions.");
                }

                if (currentBlock.Hash != _hashingService.ComputeBlockHash(currentBlock))
                    return (false, currentBlock.Index, "Block hash does not match its data.");

                if (!currentBlock.Hash.StartsWith(
                    new string('0', currentBlock.Difficulty), StringComparison.Ordinal))
                    return (false, currentBlock.Index, "Block does not meet the mining difficulty.");

                if (i == 0)
                {
                    if (currentBlock.Index != 0 || currentBlock.PrevHash != "0")
                        return (false, currentBlock.Index, "Invalid genesis block.");
                }
                else
                {
                    var previousBlock = Chain[i - 1];

                    if (currentBlock.PrevHash != previousBlock.Hash)
                        return (false, currentBlock.Index, "PreviousHash does not match the previous block.");

                    if (currentBlock.Index != previousBlock.Index + 1)
                        return (false, currentBlock.Index, "Block index sequence is invalid.");
                }

                foreach (var tx in currentBlock.Transactions)
                {
                    var validationResult = _transactionService.ValidateTransaction(tx);

                    if (!validationResult.isValid)
                        return (false, currentBlock.Index,
                            $"Invalid transaction: {validationResult.errorMessage}");
                }
            }

            return (true, null, "Blockchain integrity check passed.");
        }

        // Зміна Data без перерахунку Hash — навмисна демонстрація атаки.
        // Повертає false, якщо другого блоку ще не існує.
        public bool TamperWithSecondBlock()
        {
            if (Chain.Count < 2)
                return false;

            Chain[1].Data += " [DATA MODIFIED]";
            return true;
        }

        // Регулювання складності майнінгу
        private void AdjustDifficulty()
        {
            var recentBlocks = Chain
                .Where(b => b.Index > 0)
                .TakeLast(_adjustEveryNBlocks)
                .ToList();

            if (recentBlocks.Count < _adjustEveryNBlocks)
                return;

            var avgTime = recentBlocks.Average(b => b.MiningDuration);

            if (avgTime < _targetBlockTime)
            {
                _difficulty++;
                Console.WriteLine($"Difficulty increased to {_difficulty}");
            }
            else if (avgTime > _targetBlockTime)
            {
                _difficulty = Math.Max(1, _difficulty - 1);
                Console.WriteLine($"Difficulty decreased to {_difficulty}");
            }
        }

        // Перевірка цілісності блокчейну.
        public bool IsChainValid()
        {
            return ValidateChainDetailed().IsValid;
        }

        // Назва IsValid() відповідає формулюванню нового завдання.
        public bool IsValid()
        {
            return IsChainValid();
        }

        // Пошук блоку за індексом
        public Block? GetBlockByIndex(int index)
        {
            foreach (var block in Chain)
            {
                if (block.Index == index)
                    return block;
            }

            return null;
        }

        // Пошук блоків за ключовим словом
        public List<Block> SearchByData(string keyword)
        {
            List<Block> results = new List<Block>();

            foreach (var block in Chain)
            {
                if (block.Data.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                    results.Add(block);
            }

            return results;
        }

        // Перевірка блокчейну та формування звіту аудиту.
        public void AuditBlockchain(params Wallet[] wallets)
        {
            var issues = new List<string>();
            var transactionIds = new HashSet<string>(StringComparer.Ordinal);
            var operationCounts = new Dictionary<string, int>(StringComparer.Ordinal);

            var walletNames = (wallets ?? Array.Empty<Wallet>())
                .Where(wallet => wallet != null)
                .ToDictionary(
                    wallet => wallet.Address,
                    wallet => wallet.Name,
                    StringComparer.Ordinal);

            int totalTransactions = 0;
            decimal totalTransfers = 0;

            for (int i = 0; i < Chain.Count; i++)
            {
                var block = Chain[i];

                // 1. Check block hash
                if (block.Hash != _hashingService.ComputeBlockHash(block))
                {
                    issues.Add(
                        $"Block #{block.Index}: Hash does not match block data.");
                }

                // 2. Check Merkle Root
                if (block.MerkleRoot !=
                    _merkleService.ComputeMerkleRoot(block.Transactions))
                {
                    issues.Add(
                        $"Block #{block.Index}: Merkle Root does not match transactions.");
                }

                // 3. Check PreviousHash and block index
                if (i == 0)
                {
                    if (block.Index != 0 || block.PrevHash != "0")
                    {
                        issues.Add($"Block #{block.Index}: Invalid genesis block.");
                    }
                }
                else
                {
                    var previousBlock = Chain[i - 1];

                    if (block.PrevHash != previousBlock.Hash)
                    {
                        issues.Add(
                            $"Block #{block.Index}: PreviousHash does not match block #{previousBlock.Index}.");
                    }

                    if (block.Index != previousBlock.Index + 1)
                    {
                        issues.Add(
                            $"Block #{block.Index}: Block index sequence is invalid.");
                    }
                }

                foreach (var tx in block.Transactions)
                {
                    totalTransactions++;

                    // Check duplicate Transaction ID
                    if (!transactionIds.Add(tx.Id))
                    {
                        issues.Add(
                            $"Block #{block.Index}: Duplicate Transaction ID '{tx.Id}'.");
                    }

                    // Check transaction validity and signature
                    var txValidation = _transactionService.ValidateTransaction(tx);

                    if (!txValidation.isValid)
                    {
                        issues.Add(
                            $"Block #{block.Index}, transaction '{tx.Id}': {txValidation.errorMessage}");
                    }

                    // Exclude Coinbase from transfer statistics
                    if (!tx.IsCoinbase)
                    {
                        totalTransfers += tx.Amount;

                        if (!string.IsNullOrWhiteSpace(tx.From))
                        {
                            operationCounts[tx.From] =
                                operationCounts.GetValueOrDefault(tx.From) + 1;
                        }

                        if (!string.IsNullOrWhiteSpace(tx.To))
                        {
                            operationCounts[tx.To] =
                                operationCounts.GetValueOrDefault(tx.To) + 1;
                        }
                    }
                }
            }

            string mostActiveAddress = operationCounts.Count == 0
                ? "N/A"
                : operationCounts
                    .OrderByDescending(pair => pair.Value)
                    .ThenBy(pair => pair.Key)
                    .First().Key;

            int mostActiveOperations = operationCounts.Count == 0
                ? 0
                : operationCounts[mostActiveAddress];

            string mostActiveUser = mostActiveAddress == "N/A"
                ? "N/A"
                : walletNames.TryGetValue(mostActiveAddress, out var walletName)
                    ? $"{walletName} ({mostActiveAddress})"
                    : mostActiveAddress;

            Console.WriteLine("\n========== BLOCKCHAIN AUDIT REPORT ==========");
            Console.WriteLine($"Total blocks: {Chain.Count}");
            Console.WriteLine($"Total transactions: {totalTransactions}");
            Console.WriteLine(
                $"Total transfer amount (excluding Coinbase rewards): {totalTransfers}");

            Console.WriteLine(
                $"User with most operations: {mostActiveUser} ({mostActiveOperations} operations)");

            Console.WriteLine(
                $"Blockchain audit result: {(issues.Count == 0 ? "VALID" : "INVALID")}");

            if (issues.Count == 0)
            {
                Console.WriteLine("No integrity issues found.");
            }
            else
            {
                Console.WriteLine("Audit issues:");

                foreach (var issue in issues)
                {
                    Console.WriteLine($"- {issue}");
                }
            }

            Console.WriteLine("=============================================\n");
        }

        // Тестовий метод для демонстрації зміни суми транзакції
        // та перевірки цілісності блокчейну.

        // Аналіз фінансового стану блокчейну.
        public void EconomyAudit(params Wallet[] wallets)
        {
            var balanceService = new BalanceService();

            decimal totalBalances = 0;
            decimal totalFees = 0;
            decimal totalMinedCoins = 0;

            Console.WriteLine("\n========== ECONOMY AUDIT ==========");

            Console.WriteLine("\nWALLET BALANCES:");

            foreach (var wallet in wallets)
            {
                if (wallet == null)
                    continue;

                decimal balance = balanceService.GetBalance(
                    wallet.Address,
                    Chain);

                totalBalances += balance;

                Console.WriteLine($"{wallet.Name}: {balance} coins");
            }

            foreach (var block in Chain)
            {
                decimal blockFees = 0;

                foreach (var transaction in block.Transactions)
                {
                    if (!transaction.IsCoinbase)
                    {
                        blockFees += transaction.Fee;
                        totalFees += transaction.Fee;
                    }
                }

                foreach (var transaction in block.Transactions)
                {
                    if (transaction.IsCoinbase)
                    {
                        totalMinedCoins += transaction.Amount - blockFees;
                    }
                }
            }

            Console.WriteLine("\nECONOMY SUMMARY:");
            Console.WriteLine($"Total wallet balances: {totalBalances} coins");
            Console.WriteLine($"Total fees paid: {totalFees} coins");
            Console.WriteLine($"Total coins created by mining: {totalMinedCoins} coins");

            Console.WriteLine("===================================\n");
        }

        public (bool Success, int? BlockIndex, decimal OldAmount, decimal NewAmount)
            TamperTransactionAmountForAudit(string transactionId)
        {
            foreach (var block in Chain)
            {
                var transaction = block.Transactions.FirstOrDefault(
                    tx => !tx.IsCoinbase && tx.Id == transactionId);

                if (transaction == null)
                    continue;

                decimal oldAmount = transaction.Amount;
                transaction.Amount += 1;

                return (true, block.Index, oldAmount, transaction.Amount);
            }

            return (false, null, 0, 0);
        }
        public decimal GetTotalCoinsCreated()
        {
            decimal totalCoins = 0;

            foreach (var block in Chain)
            {
                foreach (var transaction in block.Transactions)
                {
                    if (transaction.IsCoinbase)
                    {
                        totalCoins += transaction.Amount - block.Transactions
                            .Where(tx => !tx.IsCoinbase)
                            .Sum(tx => tx.Fee);
                    }
                }
            }

            return totalCoins;
        }
        public BigInteger GetChainWork(List<Block> chain)
        {
            BigInteger totalWork = 0;

            foreach (var block in chain)
            {                
                totalWork += BigInteger.Pow(16, block.Difficulty);
            }

            return totalWork;
        }


    }
}
