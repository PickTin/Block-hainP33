
using System;
using System.Collections.Generic;
using System.Linq;
using BlockChainP33.Services;

namespace BlockChainP33
{
    public class Mempool
    {
        private const int TransactionLifetimeSeconds = 60;
        private readonly object _sync = new object();

        private readonly List<Transaction> _transactions = new List<Transaction>();

        // Stores the time when each transaction entered the mempool.
        private readonly Dictionary<string, DateTime> _addedAt =
            new Dictionary<string, DateTime>();

        private readonly TransactionService _transactionService;

        public Mempool(TransactionService transactionService)
        {
            _transactionService = transactionService
                ?? throw new ArgumentNullException(nameof(transactionService));
        }

        public int Count
        {
            get { lock (_sync) return _transactions.Count; }
        }

        public IReadOnlyList<Transaction> Pending
        {
            get { lock (_sync) return _transactions.ToArray(); }
        }

        // Total number of expired transactions removed.
        public int TotalExpiredRemoved { get; private set; }

        // Removes transactions that have been waiting for more than 60 seconds.
        public int RemoveExpiredTransactions()
        {
            lock (_sync)
            {
                DateTime now = DateTime.UtcNow;

                var expiredTransactions = _transactions
                    .Where(transaction =>
                        _addedAt.ContainsKey(transaction.Id) &&
                        (now - _addedAt[transaction.Id]).TotalSeconds >= TransactionLifetimeSeconds)
                    .ToList();

                foreach (var transaction in expiredTransactions)
                {
                    _transactions.Remove(transaction);
                    _addedAt.Remove(transaction.Id);
                }

                TotalExpiredRemoved += expiredTransactions.Count;

                if (expiredTransactions.Count > 0)
                {
                    Console.WriteLine(
                        $"Expired transactions removed: {expiredTransactions.Count}");
                }

                return expiredTransactions.Count;
            }
        }

        // Returns how long a transaction has been waiting.
        public TimeSpan GetWaitingTime(Transaction transaction)
        {
            lock (_sync)
            {
                if (transaction == null || !_addedAt.TryGetValue(
                    transaction.Id, out DateTime addedAt))
                {
                    return TimeSpan.Zero;
                }

                return DateTime.UtcNow - addedAt;
            }
        }

        public (bool isValid, string errorMessage) AddTransaction(
            Transaction transaction)
        {
            lock (_sync)
            {
                RemoveExpiredTransactions();

                return AddTransactionInternal(transaction);
            }
        }

        public (bool isValid, string errorMessage) AddTransaction(
            Transaction transaction,
            List<Block> chain,
            DateTime? restoredAtUtc = null)
        {
            lock (_sync)
            {
                RemoveExpiredTransactions();
                DateTime now = DateTime.UtcNow;
                DateTime addedAt = restoredAtUtc ?? now;
                if (addedAt > now || (now - addedAt).TotalSeconds >= TransactionLifetimeSeconds)
                    return (false, "The saved transaction has an expired or invalid admission time.");

                var basicValidation = ValidateBeforeAdding(transaction);

                if (!basicValidation.isValid)
                    return basicValidation;

                if (chain.Any(block => block.Transactions.Any(tx => tx.Id == transaction.Id)))
                    return (false, "This transaction is already confirmed.");

                var balanceValidation = _transactionService.ValidateBalance(
                    transaction, chain, _transactions);

                if (!balanceValidation.isValid)
                    return balanceValidation;

                AddTransactionToPool(transaction);
                _addedAt[transaction.Id] = addedAt;

                return (true, string.Empty);
            }
        }

        private (bool isValid, string errorMessage) AddTransactionInternal(
            Transaction transaction)
        {
            var validation = ValidateBeforeAdding(transaction);

            if (!validation.isValid)
                return validation;

            AddTransactionToPool(transaction);

            return (true, string.Empty);
        }

        private void AddTransactionToPool(Transaction transaction)
        {
            _transactions.Add(transaction);
            _addedAt[transaction.Id] = DateTime.UtcNow;
        }

        private (bool isValid, string errorMessage) ValidateBeforeAdding(
            Transaction transaction)
        {
            if (transaction == null)
                return (false, "Transaction cannot be null.");

            if (transaction.IsCoinbase)
                return (false, "Coinbase transactions can only be created when a block is mined.");

            if (string.IsNullOrWhiteSpace(transaction.Id))
                return (false, "Transaction ID is required.");

            if (_transactions.Any(t => t.Id == transaction.Id))
                return (false, "This transaction is already in the mempool.");

            return _transactionService.ValidateTransaction(transaction);
        }

        public void Revalidate(List<Block> chain)
        {
            lock (_sync)
            {
                RemoveExpiredTransactions();
                var previous = _transactions.Select(tx => (tx, addedAt: _addedAt[tx.Id])).ToList();
                _transactions.Clear();
                _addedAt.Clear();

                foreach (var (transaction, addedAt) in previous)
                    AddTransaction(transaction, chain, addedAt);
            }
        }

        public List<MempoolStorageEntry> SnapshotForStorage()
        {
            lock (_sync)
            {
                RemoveExpiredTransactions();
                return _transactions.Select(tx => new MempoolStorageEntry(tx, _addedAt[tx.Id])).ToList();
            }
        }

        // Selects transactions fairly, considering their fees.
        public List<Transaction> SelectTransactionsFairly(int max)
        {
            lock (_sync)
            {
                RemoveExpiredTransactions();

                var selectedTransactions = new List<Transaction>();
                var selectedSenders = new HashSet<string>();
                var selectedIds = new HashSet<string>();

                if (max <= 0)
                    return selectedTransactions;

                var sortedTransactions = _transactions
                    .OrderByDescending(transaction => transaction.Fee)
                    .ToList();

                // First pass: select one transaction per sender.
                foreach (var transaction in sortedTransactions)
                {
                    if (selectedTransactions.Count >= max)
                        break;

                    if (selectedSenders.Contains(transaction.From))
                        continue;

                    selectedTransactions.Add(transaction);
                    selectedSenders.Add(transaction.From);
                    selectedIds.Add(transaction.Id);
                }

                // Second pass: fill remaining positions by fee.
                foreach (var transaction in sortedTransactions)
                {
                    if (selectedTransactions.Count >= max)
                        break;

                    if (selectedIds.Contains(transaction.Id))
                        continue;

                    selectedTransactions.Add(transaction);
                    selectedIds.Add(transaction.Id);
                }

                return selectedTransactions;
            }
        }

        public List<Transaction> PeekTransactions(int max)
        {
            lock (_sync)
            {
                RemoveExpiredTransactions();

                if (max <= 0)
                    return new List<Transaction>();

                return _transactions.Take(max).ToList();
            }
        }

        // Removes only transactions included in a mined block.
        public void RemoveTransactions(List<Transaction> transactions)
        {
            lock (_sync)
            {
                if (transactions == null || transactions.Count == 0)
                    return;

                var idsToRemove = new HashSet<string>(
                    transactions.Select(t => t.Id));

                _transactions.RemoveAll(t => idsToRemove.Contains(t.Id));

                foreach (string id in idsToRemove)
                {
                    _addedAt.Remove(id);
                }
            }
        }
    }
}
