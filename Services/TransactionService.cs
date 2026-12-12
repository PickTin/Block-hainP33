
using System;
using System.Collections.Generic;

namespace BlockChainP33
{
    public class TransactionService
    {
        private readonly WalletService _walletService = new WalletService();
        private readonly BalanceService _balanceService = new BalanceService();

        // Старий варіант без комісії залишено для сумісності.
        public Transaction CreateTransaction(
            string from,
            string to,
            decimal amount,
            Wallet wallet)
        {
            return CreateTransaction(from, to, amount, 0, wallet);
        }

        // Створення та підпис транзакції з комісією.
        public Transaction CreateTransaction(
            string from,
            string to,
            decimal amount,
            decimal fee,
            Wallet wallet)
        {
            var tx = new Transaction(
                from,
                to,
                amount,
                wallet.PublicKey,
                fee);

            tx.Signature = Convert.ToBase64String(
                wallet.Sign(tx.GetDataToSign()));

            var validationResult = ValidateTransaction(tx);

            if (!validationResult.isValid)
                throw new ArgumentException(validationResult.errorMessage);

            return tx;
        }

        // Перевірка транзакції та цифрового підпису.
        public (bool isValid, string errorMessage) ValidateTransaction(
            Transaction transaction)
        {
            if (transaction == null)
                return (false, "Transaction cannot be null.");

            if (transaction.IsCoinbase)
            {
                if (string.IsNullOrWhiteSpace(transaction.To))
                    return (false, "Miner address is required.");

                if (transaction.Amount <= 0)
                    return (false, "Mining reward must be greater than zero.");

                return (true, string.Empty);
            }

            if (string.IsNullOrWhiteSpace(transaction.From))
                return (false, "Sender address is required.");

            if (string.IsNullOrWhiteSpace(transaction.To))
                return (false, "Recipient address is required.");

            if (transaction.Amount <= 0)
                return (false, "Transaction amount must be greater than zero.");

            if (transaction.Fee < 0)
                return (false, "Transaction fee cannot be negative.");

            // Перевірка переповнення decimal.
            if (transaction.Amount > decimal.MaxValue - transaction.Fee)
                return (false, "Transaction amount and fee exceed maximum allowed value.");

            if (transaction.PublicKey == null || transaction.PublicKey.Length == 0)
                return (false, "Public key is required.");

            if (string.IsNullOrWhiteSpace(transaction.Signature))
                return (false, "Signature is required.");

            if (!WalletService.IsValidAddress(transaction.From))
                return (false, "Invalid sender address.");

            if (!WalletService.IsValidAddress(transaction.To))
                return (false, "Invalid recipient address.");

            string expectedAddress =
                _walletService.GetAddress(transaction.PublicKey);

            if (transaction.From != expectedAddress)
                return (false, "Sender address does not match public key.");

            bool signatureIsValid = _walletService.VerifySignature(
                transaction.GetDataToSign(),
                transaction.Signature,
                transaction.PublicKey);

            if (!signatureIsValid)
                return (false, "Invalid signature.");

            return (true, string.Empty);
        }

        // Перевірка балансу з урахуванням комісії та Mempool.
        public (bool isValid, string errorMessage) ValidateBalance(
            Transaction transaction,
            List<Block> chain,
            List<Transaction> mempool)
        {
            if (transaction == null)
                return (false, "Transaction cannot be null.");

            if (transaction.IsCoinbase)
                return (true, string.Empty);

            var validationResult = ValidateTransaction(transaction);

            if (!validationResult.isValid)
                return validationResult;

            decimal totalAmount = transaction.Amount + transaction.Fee;

            if (!_balanceService.HasSufficientBalance(
                transaction.From,
                totalAmount,
                chain,
                mempool))
            {
                return (false, "Insufficient balance for the transaction and fee.");
            }

            return (true, string.Empty);
        }
    }
}
