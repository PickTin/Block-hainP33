
using System;
using System.Collections.Generic;
using System.Linq;

namespace BlockChainP33
{
    public class Mempool
    {
        // Колекція транзакцій, які ще не були включені до блокчейну.
        private readonly List<Transaction> _transactions = new List<Transaction>();

        // Сервіс для створення та перевірки транзакцій.
        private readonly TransactionService _transactionService;

        public Mempool(TransactionService transactionService)
        {
            _transactionService = transactionService
                ?? throw new ArgumentNullException(nameof(transactionService));
        }

        // Кількість транзакцій, які очікують на майнінг.
        public int Count => _transactions.Count;

        // Отримання списку транзакцій без можливості змінювати його напряму.
        public IReadOnlyList<Transaction> Pending => _transactions.AsReadOnly();

        // Додавання транзакції після перевірки її даних та цифрового підпису.
        public (bool isValid, string errorMessage) AddTransaction(Transaction transaction)
        {
            return AddTransactionInternal(transaction);
        }

        // Додавання транзакції з додатковою перевіркою балансу відправника.
        public (bool isValid, string errorMessage) AddTransaction(
            Transaction transaction,
            List<Block> chain)
        {
            var basicValidation = ValidateBeforeAdding(transaction);

            if (!basicValidation.isValid)
                return basicValidation;

            var balanceValidation = _transactionService.ValidateBalance(
                transaction, chain, _transactions);

            if (!balanceValidation.isValid)
                return balanceValidation;

            _transactions.Add(transaction);

            return (true, string.Empty);
        }

        // Виконання базової перевірки та додавання транзакції.
        private (bool isValid, string errorMessage) AddTransactionInternal(
            Transaction transaction)
        {
            var validation = ValidateBeforeAdding(transaction);

            if (!validation.isValid)
                return validation;

            _transactions.Add(transaction);

            return (true, string.Empty);
        }

        // Перевірка транзакції перед додаванням до мемпулу.
        private (bool isValid, string errorMessage) ValidateBeforeAdding(
            Transaction transaction)
        {
            if (transaction == null)
                return (false, "Transaction cannot be null.");

            // Coinbase створюється майнером під час формування нового блоку.
            if (transaction.IsCoinbase)
                return (false, "Coinbase transactions can only be created when a block is mined.");

            // Перевірка наявності такої транзакції в мемпулі.
            if (_transactions.Any(t => t.Id == transaction.Id))
                return (false, "This transaction is already in the mempool.");

            return _transactionService.ValidateTransaction(transaction);
        }

        // Справедливий вибір транзакцій для наступного блоку.
        
        // Справедливий вибір транзакцій для наступного блоку
        // з урахуванням розміру комісії.
        public List<Transaction> SelectTransactionsFairly(int max)
        {
            var selectedTransactions = new List<Transaction>();

            var selectedSenders = new HashSet<string>();
            var selectedIds = new HashSet<string>();

            if (max <= 0)
                return selectedTransactions;

            // Сортуємо транзакції за комісією від більшої до меншої.
            var sortedTransactions = _transactions
                .OrderByDescending(transaction => transaction.Fee)
                .ToList();

            // Перший прохід: вибираємо по одній транзакції
            // від кожного відправника з пріоритетом більшої комісії.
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

            // Другий прохід: заповнюємо вільні місця
            // рештою транзакцій за розміром комісії.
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


        // Старий метод залишено для сумісності з попереднім кодом.
        // Для майнінгу тепер використовується SelectTransactionsFairly().
        public List<Transaction> PeekTransactions(int max)
        {
            if (max <= 0)
                return new List<Transaction>();

            return _transactions.Take(max).ToList();
        }

        // Видалення лише тих транзакцій, які були включені до блоку.
        public void RemoveTransactions(List<Transaction> transactions)
        {
            if (transactions == null || transactions.Count == 0)
                return;

            var idsToRemove = new HashSet<string>(
                transactions.Select(t => t.Id));

            _transactions.RemoveAll(t => idsToRemove.Contains(t.Id));
        }
    }
}
