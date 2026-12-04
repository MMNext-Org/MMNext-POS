using System.Text.RegularExpressions;

namespace MMNextPOS.Application.Services
{
    public static class CredentialTextSanitizer
    {
        private const string CredentialKeyAndAssignmentPattern =
            @"(?<prefix>(?<!X-)\b(?:password|pwd|passwd|user[\s_-]*id|userid|uid|username|user|api[\s_-]*key|apikey|access[\s_-]*key|accesskey|access[\s_-]*token|accesstoken|client[\s_-]*secret|clientsecret|secret|token|"
            + @"credential(?:s)?|refresh[\s_-]*token|id[\s_-]*token|oauth[\s_-]*token|session[\s_-]*token)\s*[:=]\s*)";
        private const string QuotedValueBoundaryPattern = @"(?=[\s,;:)\]]|[!""']|$)";
        private const string QuotedCredentialValuePattern =
            @"""(?:[^""]|"""")*(?<!\\)""" + QuotedValueBoundaryPattern +
            @"|'(?:[^']|'')*(?<!\\)'" + QuotedValueBoundaryPattern;
        private const string HeaderCredentialTokenPattern = @"[A-Za-z0-9_~+/-](?:[A-Za-z0-9._~+/-]*[A-Za-z0-9_~+/-])?(?:\.+(?=[\s,;:)\]]|[!""']|$))?=*";

        private static readonly Regex FreeTextCredentialPattern = new(
            CredentialKeyAndAssignmentPattern + "(?<value>" + QuotedCredentialValuePattern + @"|[\s\S]+)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
        private static readonly Regex ApiKeyHeaderPattern = new(
            @"(?<prefix>\bX-API-Key\s*[:=]\s*)" + HeaderCredentialTokenPattern,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
        private static readonly Regex CookieHeaderPattern = new(
            @"(?<prefix>\b(?:Set-Cookie|Cookie)\s*[:=]\s*)(?=[^\r\n]*=)[^\r\n]*",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
        private static readonly Regex UriCredentialPattern = new(
            @"(?<prefix>\b[a-z][a-z0-9+.-]*://)[^/@\s:]+:[^/@\s]+@",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
        private static readonly Regex BearerCredentialPattern = new(
            @"(?<prefix>\bAuthorization\s*[:=]\s*Bearer\s+)" + HeaderCredentialTokenPattern,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
        private static readonly Regex BasicCredentialPattern = new(
            @"(?<prefix>\bAuthorization\s*[:=]\s*Basic\s+)[A-Za-z0-9+/]+={0,2}",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        /// <summary>
        /// Redacts credential-like free text. Balanced single- or double-quoted values stop at an
        /// unambiguous closing delimiter, including across lines; doubled quotes remain supported.
        /// Braces are ordinary characters in the application's MySqlConnector connection strings, not
        /// a quoting delimiter. Unquoted, malformed, or escaped-quote-ambiguous values extend to the
        /// end of the diagnostic text; this can hide subsequent diagnostic text. Semicolons are not
        /// treated as separators because they may be part of the secret.
        /// </summary>
        public static string? Sanitize(string? text)
        {
            if (text is null)
            {
                return null;
            }

            var redactedText = CookieHeaderPattern.Replace(
                text,
                match => match.Groups["prefix"].Value + "[REDACTED]");
            redactedText = ApiKeyHeaderPattern.Replace(
                redactedText,
                match => match.Groups["prefix"].Value + "[REDACTED]");
            redactedText = FreeTextCredentialPattern.Replace(
                redactedText,
                match => match.Groups["prefix"].Value + "[REDACTED]");
            redactedText = UriCredentialPattern.Replace(
                redactedText,
                match => match.Groups["prefix"].Value + "[REDACTED]@");
            redactedText = BearerCredentialPattern.Replace(
                redactedText,
                match => match.Groups["prefix"].Value + "[REDACTED]");
            return BasicCredentialPattern.Replace(
                redactedText,
                match => match.Groups["prefix"].Value + "[REDACTED]");
        }
    }
}
