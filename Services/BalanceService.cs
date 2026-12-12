
using System;
using System.Collections.Generic;

namespace BlockChainP33
{
    public class BalanceService
    {
        // Обчислення балансу для конкретної адреси.
        public decimal GetBalance(string address, List<Block> chain)
        {
            if (string.IsNullOrWhiteSpace(address) || chain == null)
                return 0;

            decimal balance = 0;

            foreach (var block in chain)
            {
                foreach (var transaction in block.Transactions)
                {
                    if (transaction.To == address)
                    {
                        balance += transaction.Amount;
                    }
                    else if (transaction.From == address && !transaction.IsCoinbase)
                    {
                        balance -= transaction.Amount + transaction.Fee;
                    }
                }
            }

            return balance;
        }

        // Перевірка достатності балансу з урахуванням очікуваних транзакцій.
        public bool HasSufficientBalance(
            string address,
            decimal amount,
            List<Block> chain,
            List<Transaction> mempool)
        {
            var balance = GetBalance(address, chain);

            if (mempool != null)
            {
                foreach (var transaction in mempool)
                {
                    if (transaction.From == address && !transaction.IsCoinbase)
                    {
                        balance -= transaction.Amount + transaction.Fee;
                    }
                }
            }

            return balance >= amount;
        }
    }
}
