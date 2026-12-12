
using System;
using System.Security.Cryptography;

namespace BlockChainP33
{
    public class WalletService
    {
        // Creates a new wallet
        public Wallet CreateWallet(string name)
        {
            using var ecdsa = ECDsa.Create();

            // Generate private and public keys
            byte[] privateKey = ecdsa.ExportECPrivateKey();
            byte[] publicKey = ecdsa.ExportSubjectPublicKeyInfo();

            // Generate wallet address from the public key
            string address = GetAddress(publicKey);

            return new Wallet(name, address, publicKey, privateKey);
        }

        // Generates a wallet address
        public string GetAddress(byte[] publicKey)
        {
            if (publicKey == null || publicKey.Length == 0)
                throw new ArgumentException("Public key is required.");

            using var sha256 = SHA256.Create();

            byte[] hash = sha256.ComputeHash(publicKey);

            return Convert.ToHexString(hash).ToLowerInvariant()[..40];
        }

        // Checks wallet address format
        public static bool IsValidAddress(string address)
        {
            if (string.IsNullOrEmpty(address) || address.Length != 40)
                return false;

            foreach (char c in address)
            {
                if (!Uri.IsHexDigit(c))
                    return false;
            }

            return true;
        }

        // Verifies a digital signature
        public bool VerifySignature(byte[] data, string signature, byte[] publicKey)
        {
            if (data == null ||
                string.IsNullOrWhiteSpace(signature) ||
                publicKey == null ||
                publicKey.Length == 0)
            {
                return false;
            }

            try
            {
                using var ecdsa = ECDsa.Create();

                // Import the public key
                ecdsa.ImportSubjectPublicKeyInfo(publicKey, out _);

                // Convert Base64 signature to bytes
                byte[] signatureBytes = Convert.FromBase64String(signature);

                return ecdsa.VerifyData(
                    data,
                    signatureBytes,
                    HashAlgorithmName.SHA256
                );
            }
            catch (CryptographicException)
            {
                return false;
            }
            catch (FormatException)
            {
                return false;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }
    }
}
