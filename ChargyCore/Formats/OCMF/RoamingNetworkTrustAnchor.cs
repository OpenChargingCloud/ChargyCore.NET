/*
 * Copyright (c) 2018-2027 GraphDefined GmbH <achim.friedland@graphdefined.com>
 * This file is part of ChargyCore <https://github.com/OpenChargingCloud/ChargyCore.NET>
 *
 * Licensed under the Affero GPL license, Version 3.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *     http://www.gnu.org/licenses/agpl.html
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

using System.Globalization;
using System.Text;

using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

namespace cloud.charging.open.chargy.Formats.OCMF
{

    /// <summary>
    /// What a verifier pins of a roaming network: its identification, the identity keys of its operator per holder
    /// and how many holders have to agree. Read from the text of its QR code, <c>WWCP/TA-2:…</c>, or from its URL,
    /// <c>https://…/RNs/{RN_Id}?keys=…&amp;minConsensus=…&amp;alsoAt=…</c>, by the rules of the <c>TrustAnchor</c> of
    /// @open-charging-cloud/wwcp-poi 0.10.0.
    /// </summary>
    internal sealed class RoamingNetworkTrustAnchor
    {

        #region Data

        private const String           QRCodePrefix   = "WWCP/TA-2:";
        private const String           Context        = "https://open.charging.cloud/contexts/wwcp/roamingNetwork/trustAnchor/v2";
        private const String           Base45         = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:";
        private const Int32            MaxLength      = 16384;

        private static readonly UTF8Encoding StrictUTF8 = new (false, true);

        private readonly Dictionary<String, Int32> holderOf;

        #endregion

        #region Properties

        /// <summary>The identification of the roaming network.</summary>
        public String                 NetworkId       { get; }

        /// <summary>How many holders have to agree.</summary>
        public Int32                  MinConsensus    { get; }

        /// <summary>The identifications of the identity keys of all holders.</summary>
        public IReadOnlySet<String>   Keys            { get; }

        #endregion

        #region Constructor(s)

        private RoamingNetworkTrustAnchor(String                                NetworkId,
                                          IReadOnlyList<IReadOnlyList<String>>  Holders,
                                          Int32                                 MinConsensus)
        {

            this.NetworkId     = NetworkId;
            this.MinConsensus  = MinConsensus;
            this.holderOf      = [];

            for (var holder = 0; holder < Holders.Count; holder++)
                foreach (var key in Holders[holder])
                    holderOf.Add(key, holder);

            this.Keys          = holderOf.Keys.ToHashSet(StringComparer.Ordinal);

        }

        #endregion


        #region Parse(Text)

        /// <summary>
        /// Read a trust anchor as scanned or configured.
        /// </summary>
        /// <param name="Text">The text of its QR code, or its URL.</param>
        /// <exception cref="InvalidDataException">When it is none. The message is a short reason.</exception>
        public static RoamingNetworkTrustAnchor Parse(String Text)
        {

            Require(Text.Length <= MaxLength, "anchor-format");

            var text = Text.Trim();

            if (text.StartsWith(QRCodePrefix, StringComparison.Ordinal))
                return FromCBOR(FromBase45(text[QRCodePrefix.Length..]));

            Require(IsHTTP(text), "anchor-format");

            return FromURL(text);

        }

        #endregion

        #region NamesTheSameHolders(IdentityKeys)

        /// <summary>
        /// Whether a key statement names the holders of the trusted keys as this trust anchor does: one name for all
        /// keys of a holder, and another one for those of every other. So no holder counts twice by naming one of its
        /// keys as someone else's.
        /// </summary>
        /// <param name="IdentityKeys">The identifications of the identity keys and the names of their holders.</param>
        public Boolean NamesTheSameHolders(IEnumerable<(String KeyId, String Holder)> IdentityKeys)
        {

            var nameOf  = new Dictionary<Int32,  String>();
            var named   = new Dictionary<String, Int32> (StringComparer.Ordinal);

            foreach (var (keyId, name) in IdentityKeys)
            {

                if (!holderOf.TryGetValue(keyId, out var holder))
                    continue;

                if (nameOf.TryGetValue(holder, out var otherName) && otherName != name ||
                    named. TryGetValue(name,   out var other)     && other     != holder)
                    return false;

                nameOf[holder]  = name;
                named [name]    = holder;

            }

            return true;

        }

        #endregion


        #region (private) FromURL (URL)

        private static RoamingNetworkTrustAnchor FromURL(String URL)
        {

            Require(IsWellWritten(URL), "anchor-url");

            var fragmentAt  = URL.IndexOf('#');
            var beforeHash  = fragmentAt < 0 ? URL : URL[..fragmentAt];
            var queryAt     = beforeHash.IndexOf('?');
            var networkURL  = queryAt    < 0 ? beforeHash : beforeHash[..queryAt];

            var keys        = new List<String>();
            var consensus   = new List<String>();
            var urls        = new List<String> { networkURL };

            foreach (var parameter in queryAt < 0 ? [] : beforeHash[(queryAt + 1)..].Split('&'))
            {

                var at = parameter.IndexOf('=');

                if (at < 0)
                    continue;

                var value = parameter[(at + 1)..];

                switch (parameter[..at])
                {

                    case "keys":
                        keys.     Add(value);
                        break;

                    case "minConsensus":
                        consensus.Add(value);
                        break;

                    case "alsoAt":
                        var url = Unescape(value);
                        Require(url is not null, "anchor-url");
                        urls.     Add(url!);
                        break;

                }

            }

            Require(keys.Count == 1, "anchor-keys");

            var minConsensus = 1;

            Require(consensus.Count == 0 ||
                   (consensus.Count == 1 &&
                    consensus[0].Length is >= 1 and <= 3 &&
                    consensus[0][0] != '0' &&
                    consensus[0].All(Char.IsAsciiDigit) &&
                    Int32.TryParse(consensus[0], NumberStyles.None, CultureInfo.InvariantCulture, out minConsensus)),
                    "anchor-threshold");

            // A broken escape stays as written and then names no key.
            return Create(null,
                          urls,
                          [ .. (Unescape(keys[0]) ?? keys[0]).Split(',').Select(holder => holder.Split(';')) ],
                          minConsensus);

        }

        #endregion

        #region (private) FromCBOR(Bytes)

        private static RoamingNetworkTrustAnchor FromCBOR(Byte[] Bytes)
        {

            // One trust anchor has one QR code, so only the deterministic encoding is read.
            Require(CBORValue.TryParse(Bytes, out var cbor, out _, CBORReaderOptions.Canonical) &&
                    cbor.Kind == CBORValueKind.Map, "anchor-cbor");

            var values = new Dictionary<String, CBORValue>(StringComparer.Ordinal);

            foreach (var (key, value) in cbor.AsMap())
            {
                Require(key.Kind == CBORValueKind.TextString && values.TryAdd(key.AsText(), value), "anchor-cbor");
            }

            static Boolean IsText(CBORValue value)
                => value.Kind == CBORValueKind.TextString;

            Require(!values.TryGetValue("@context", out var context) || (IsText(context) && context.AsText() == Context), "anchor-context");
            Require( values.TryGetValue("@id",      out var id)      &&  IsText(id)      && id.AsText().Trim().Length > 0, "anchor-network");
            Require( values.TryGetValue("urls",     out var urls)    &&  urls.Kind == CBORValueKind.Array && urls.AsArray().All(IsText), "anchor-url");
            Require( values.TryGetValue("keys",     out var keys)    &&  keys.Kind == CBORValueKind.Array, "anchor-keys");

            foreach (var property in new[] { "name", "description" })
                Require(!values.TryGetValue(property, out var texts) ||
                        (texts.Kind == CBORValueKind.Map && texts.AsMap().All(text => IsText(text.Key) && IsText(text.Value))), "anchor-text");

            static String KeyId(CBORValue value)
            {
                Require(value.Kind == CBORValueKind.ByteString && value.AsBytes().Length == 32, "anchor-keys");
                return Convert.ToHexStringLower(value.AsBytes());
            }

            var minConsensus = 1;

            if (values.TryGetValue("minConsensus", out var given))
            {
                Require(given.Kind == CBORValueKind.UnsignedInteger && given.TryGetInt64(out var number) && number is >= 1 and <= 255, "anchor-threshold");
                minConsensus = (Int32) given.AsInt64();
            }

            return Create(id.AsText(),
                          [ .. urls.AsArray().Select(url => url.AsText()) ],
                          [ .. keys.AsArray().Select(holder => holder.Kind == CBORValueKind.Array
                                                                   ? holder.AsArray().Select(KeyId).ToArray()
                                                                   : [ KeyId(holder) ]) ],
                          minConsensus);

        }

        #endregion

        #region (private) Create  (NetworkId, URLs, Holders, MinConsensus)

        private static RoamingNetworkTrustAnchor Create(String?                  NetworkId,
                                                        IReadOnlyList<String>    URLs,
                                                        IReadOnlyList<String[]>  Holders,
                                                        Int32                    MinConsensus)
        {

            Require(URLs.Count > 0 && URLs.Distinct(StringComparer.Ordinal).Count() == URLs.Count, "anchor-url");

            String? networkId = null;

            // The URLs are not requested here. But whoever shows or follows them must reach the network that is named.
            foreach (var url in URLs)
            {

                Require(IsHTTP(url) && IsWellWritten(url) && url.IndexOfAny([ '?', '#' ]) < 0, "anchor-url");

                var ofURL = NetworkIdOf(url);

                Require(ofURL is not null && (networkId ?? ofURL) == ofURL, "anchor-network");

                networkId = ofURL;

            }

            // An identification has no white space around it.
            Require(networkId!.Trim() == networkId && (NetworkId ?? networkId) == networkId, "anchor-network");

            var keys = Holders.SelectMany(holder => holder).ToArray();

            Require(keys.Length > 0 &&
                    Holders.All(holder => holder.Length > 0) &&
                    keys.   All(key    => key.Length == 64 && key.All(Char.IsAsciiHexDigitLower)) &&
                    keys.Distinct(StringComparer.Ordinal).Count() == keys.Length, "anchor-keys");

            Require(MinConsensus >= 1 && MinConsensus <= Holders.Count, "anchor-threshold");

            return new RoamingNetworkTrustAnchor(networkId, Holders, MinConsensus);

        }

        #endregion


        #region (private) URLs

        private static Boolean IsHTTP(String URL)

            => URL.StartsWith("http://",  StringComparison.OrdinalIgnoreCase) ||
               URL.StartsWith("https://", StringComparison.OrdinalIgnoreCase);


        /// <summary>
        /// Whether everybody reads the same host from this absolute URL: no white space, control characters or
        /// backslash, no user information, a valid host in ASCII and a port from 1 to 65535, if any.
        /// So nobody takes the user of <c>https://hub.example@evil.example/…</c> for the host.
        /// </summary>
        private static Boolean IsWellWritten(String URL)
        {

            if (URL.Any(character => Char.IsWhiteSpace(character) || Char.IsControl(character) || character is '\\' or '\uFEFF'))
                return false;

            var rest       = URL[(URL.IndexOf("://", StringComparison.Ordinal) + 3)..];
            var end        = rest.IndexOfAny([ '/', '?', '#' ]);
            var authority  = end < 0 ? rest : rest[..end];

            if (authority.Any(character => character is '@' or '%' || !Char.IsAscii(character)))
                return false;

            // The first ":" behind an IPv6 address in brackets, or else the first one.
            var portAt     = authority.IndexOf(':', Math.Max(0, authority.LastIndexOf(']')));
            var host       = portAt < 0 ? authority : authority[..portAt];

            if (portAt >= 0)
            {

                var port = authority[(portAt + 1)..];

                if (port.Length is < 1 or > 5 || port[0] == '0' || !port.All(Char.IsAsciiDigit) ||
                    Int32.Parse(port, NumberStyles.None, CultureInfo.InvariantCulture) > 65535)
                    return false;

            }

            return host.StartsWith('[')
                       ? host.EndsWith(']') && IsIPv6(host[1..^1])
                       : IsIPv4OrName(host.EndsWith('.') ? host[..^1] : host);

        }


        /// <summary>
        /// Whether this is a domain name, or an IPv4 address where its last label is a number. A host such as
        /// <c>192.0.2.010</c> is read as another address by some, and looked up as a name by others.
        /// </summary>
        private static Boolean IsIPv4OrName(String Name)
        {

            var labels = Name.Split('.');

            if (Name.Length > 253 ||
                labels.Any(label => label.Length is < 1 or > 63 ||
                                    label[0]  == '-' ||
                                    label[^1] == '-' ||
                                   !label.All(character => Char.IsAsciiLetterOrDigit(character) || character == '-')))
                return false;

            var last = labels[^1];

            return !last.All(Char.IsAsciiDigit) &&
                   !(last.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && last[2..].All(Char.IsAsciiHexDigit)) ||
                   IsIPv4(Name);

        }


        private static Boolean IsIPv4(String Text)
        {

            var octets = Text.Split('.');

            return octets.Length == 4 &&
                   octets.All(octet => octet.Length is >= 1 and <= 3 &&
                                       octet.All(Char.IsAsciiDigit) &&
                                      (octet.Length == 1 || octet[0] != '0') &&
                                       Int32.Parse(octet, NumberStyles.None, CultureInfo.InvariantCulture) <= 255);

        }


        /// <summary>
        /// Whether this is an IPv6 address, which may end in an IPv4 address.
        /// </summary>
        private static Boolean IsIPv6(String Text)
        {

            var halves = Text.Split("::");

            if (halves.Length > 2)
                return false;

            // How many groups of 16 bits these are, or null when they are none.
            static Int32? Groups(String half, Boolean mayEndInIPv4)
            {

                if (half.Length == 0)
                    return 0;

                var groups  = half.Split(':');
                var ipv4    = mayEndInIPv4 && IsIPv4(groups[^1]);

                return groups[..(ipv4 ? ^1 : ^0)].All(group => group.Length is >= 1 and <= 4 && group.All(Char.IsAsciiHexDigit))
                           ? groups.Length + (ipv4 ? 1 : 0)
                           : null;

            }

            return halves.Length == 1
                       ? Groups(halves[0], true) == 8
                       : Groups(halves[0], false) + Groups(halves[1], true) <= 7;

        }


        /// <summary>
        /// The roaming network the path of this URL names as its last segment, <c>~/RNs/{RN_Id}</c>, or null.
        /// </summary>
        private static String? NetworkIdOf(String URL)
        {

            var rest      = URL[(URL.IndexOf("://", StringComparison.Ordinal) + 3)..];
            var pathAt    = rest.IndexOf('/');
            var segments  = pathAt < 0
                                ? []
                                : rest[pathAt..].Replace("//", "/").TrimEnd('/').Split('/');

            return segments.Length >= 2 && segments[^2] == "RNs" && Unescape(segments[^1]) is { Length: > 0 } networkId
                       ? networkId
                       : null;

        }


        /// <summary>
        /// The text without its percent-encoding, or null when an escape is broken or no UTF-8.
        /// </summary>
        private static String? Unescape(String Text)
        {

            if (!Text.Contains('%'))
                return Text;

            try
            {

                var bytes    = StrictUTF8.GetBytes(Text);
                var decoded  = new List<Byte>(bytes.Length);

                for (var i = 0; i < bytes.Length; i++)
                {

                    if (bytes[i] != '%')
                    {
                        decoded.Add(bytes[i]);
                        continue;
                    }

                    if (i + 2 >= bytes.Length || !Char.IsAsciiHexDigit((Char) bytes[i + 1]) || !Char.IsAsciiHexDigit((Char) bytes[i + 2]))
                        return null;

                    decoded.Add(Convert.FromHexString(Encoding.ASCII.GetString(bytes, i + 1, 2))[0]);
                    i += 2;

                }

                return StrictUTF8.GetString([ .. decoded ]);

            }
            catch (ArgumentException)
            {
                return null;
            }

        }

        #endregion

        #region (private) FromBase45(Text)

        private static Byte[] FromBase45(String Text)
        {

            var bytes = new List<Byte>(Text.Length / 3 * 2 + 1);

            for (var i = 0; i < Text.Length; i += 3)
            {

                var length  = Math.Min(3, Text.Length - i);
                var value   = 0;

                for (var j = length - 1; j >= 0; j--)
                {
                    var digit = Base45.IndexOf(Text[i + j]);
                    Require(digit >= 0, "anchor-base45");
                    value = value * 45 + digit;
                }

                Require(length == 3 ? value <= 65535 : length == 2 && value <= 255, "anchor-base45");

                if (length == 3)
                    bytes.Add((Byte) (value >> 8));

                bytes.Add((Byte) (value & 255));

            }

            return [ .. bytes ];

        }

        #endregion

        #region (private) Require(Condition, Reason)

        private static void Require([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] Boolean Condition, String Reason)
        {
            if (!Condition)
                throw new InvalidDataException(Reason);
        }

        #endregion

    }

}
