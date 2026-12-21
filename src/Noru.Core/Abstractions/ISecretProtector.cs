namespace Noru.Core.Abstractions;

public interface ISecretProtector
{
    byte[] Protect(string plainText);
    string Unprotect(byte[] protectedValue);
}
