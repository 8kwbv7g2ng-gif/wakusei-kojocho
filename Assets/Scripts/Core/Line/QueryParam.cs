using System;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>URL のクエリに name=value があるか (新核の隠し入口 ?core=2 と確かめ用の印に使う。URL は読むだけ)。</summary>
    public static class QueryParam
    {
        /// <summary>完全に一致するときだけ true (core=20・xcore=2・#core=2 には反応しない)。</summary>
        public static bool Has(string url, string name, string value)
        {
            if (string.IsNullOrEmpty(url)) return false;
            // # より後ろ (ページ内の印) はクエリではない
            int hash = url.IndexOf('#');
            int q = url.IndexOf('?');
            if (q < 0 || (hash >= 0 && hash < q)) return false;
            string query = hash < 0 ? url.Substring(q + 1) : url.Substring(q + 1, hash - q - 1);
            foreach (var part in query.Split('&'))
            {
                int eq = part.IndexOf('=');
                if (eq < 0) continue;
                if (string.Equals(part.Substring(0, eq), name, StringComparison.Ordinal) &&
                    string.Equals(part.Substring(eq + 1), value, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }
    }
}
