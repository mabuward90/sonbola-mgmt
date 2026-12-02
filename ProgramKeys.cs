namespace LicenceIssuer
{
    /// <summary>
    /// The PUBLIC halves of the three signing keys, exactly as Sonbola Desktop carries them (copied from its source, 2026-11-18):
    /// Licence.PublicKeyXml (system_code\Licence.cs), DbPatches.PublicKeyXml (system_code\DbPatches.cs) and
    /// CustomReports.PublicKeyXml (DB\CustomReports.cs). The admin centre no longer links the desktop program (it made the tool
    /// 115 MB and slow); the test ProgramKeys_are_the_desktops_own reads the three source files and fails the day one changes.
    /// Since the two keys (docs/TWO-KEYS.md, 2026-12-02) the centre signs only with Licence and Update; DbPatch and CustomReports
    /// stay for the record (the program keeps them to accept what was signed before) and sign nothing new.
    /// </summary>
    public static class ProgramKeys
    {
        /// <summary>
        /// The release-signing key's public half (UpdateSignature.PublicKeyXml in Project 1\system_code\AutoUpdate, 2026-11-27).
        /// The private half was made on 2026-11-27 in «المفاتيح» (update-signing-private.xml, the owner's PC only); this public half
        /// is also the admin site's RELEASE_PUBLIC_KEY (_core.php). Were it empty the centre would refuse to sign a release
        /// (ReleaseSigner.Sign), so no signature the customers' copies would refuse is ever written.
        /// </summary>
        public const string Update = "<RSAKeyValue><Modulus>xosdcaPMhiD+BH0YFYp5a1TLOTD3+tNVqMbgbYqaRBFFipbWno1UQvlPjupnPj9bHeacU90UnRSgAC7DKugzSTVnKd9kmYHI4KQfh10rG7AcWAqyODNoNjltrAshon4U5y+Bdt9aLvVNOCJlU+KU+rs9w/hRllDuhFmLUjx95tRd4qNkxDI6bdBEGftMJm3QF6crJ4hJhlOENFqGC2keOacg4X/6TX5uWJWThQARTihV/oWr0yyqEbhhI6Jk37nDI1jxczlYnT8/zXPeAKV++2Lhn2osqpK0w78ED1ozjrZEHvXaPTxe+jUiaG5MxvySRrr4cPUkGd+4msMO4pUUwQ==</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";
        public const string Licence = "<RSAKeyValue><Modulus>2FWu2CEz4Ovw6Q3adE/uWR+m67Wf7Os9fKTBJOYxLlcE+ClK5ga9+K/ADl4Uhn7WJUMdCCvRcKrMGalPE4zjEqif1u1O8oFrZBe8Z9hVEoacYduHRRJmTN/BXVIA1UthqAufbvVI4gK6dKz/6IyhAG5r15wAOADjxQIo7U9Yh5Ez+5I9igsncbzwWo8CVGcwq5eRaRZFckbMh2/GQmdFAC1JWRob3n6L2FxrWtLNYxxQXLKxNFtpQTtRJcPk0qAw319HsLAo32KHkQeRy87MGd21voX49bqIL/Aw/uVEwxLlp6CVTZAzqBW8bOavYgCeLx6Y+b78h8XBjUebNk6wMQ==</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";
        public const string DbPatch = "<RSAKeyValue><Modulus>lX9c7EVFxDrv/qHuCEX6ZYVAho6V/zYWNSkJeYpzwhFYSwkGkrhVdoS4z4t9dqIJzXb6EedWjJXmNMMt4OFyZDnRqw2cjt6Udg13iKA7YMQ9OGbBEZUQck4ITF3dZEMOhrM2EwFI6XQ7hqNq0LuMs5FDIaHLyjiyttFQBeLckShuwO2hIHpW+rl/uR56TMK3MOSV2N6rhwTwEoBGslVSshsdoBu9tQBDdligK/NSnkYrLbX0urDjuGq3gyaCVHr6f79+rfwpqi/UBXpk9NtYKL4s1tqlTPmS6MZpuvpsHTLdn/itaD8T7DXP78Fy4ESyKZK8BPJEAL2mHhgUXMfqZQ==</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";
        public const string CustomReports = "<RSAKeyValue><Modulus>y8qxXIqZ6vl/FAo0WOT7BtmjlxoCKGcWkQ6yzP2g0A8UyAHBf22iuqfTUsWI1VLSbVcrfQF+c8xCBZp0nEP/ZbDwFDZBVctzCvvv+bhvB0cnUfIs9nb2ATVMGAB9XSqymHr/ZRWiD2nbZfoQL4lmuFBWK5u+kbUBtm/tmB5piaYpl7SNUosyRT4yCjmYguzFH7aNLpd3H9MBXOelpZTS6GyOaozWgH6GnZdJUIaTXaHHf9B4QpNyF2M6FQB+UUXFj0UXSwBiFhUZs7fYytF5DCJH4sHObfgWs6OMjePVQoxRbXjGsRGV28oZZkWhuy3IqjOPh6qMLf72j/Q+e/2vcQ==</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";
    }
}
