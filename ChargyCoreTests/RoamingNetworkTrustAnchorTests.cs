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

using System.Text;

using org.GraphDefined.Vanaheimr.MetrologicalCBOR;

using cloud.charging.open.chargy.Formats.OCMF;

namespace cloud.charging.open.chargy.tests
{

    /// <summary>
    /// The trust anchors of a roaming network, by the cases of <c>tests/trustAnchor.test.ts</c> of WWCP_POI.TS 0.10.0.
    /// </summary>
    [TestFixture]
    public class RoamingNetworkTrustAnchorTests
    {

        #region Data

        private static readonly String KeyA = new ('a', 64);
        private static readonly String KeyB = new ('b', 64);

        private const String Mirror = "https://mirror.example/RNs/rn1";

        private static CBORValue T(String text)
            => CBORValue.FromText(text);

        private static CBORValue Key(Byte value)
            => CBORValue.FromBytes([ .. Enumerable.Repeat(value, 32) ]);

        private static String QRCode(Byte[] cbor)
        {

            const String alphabet = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:";
            var text = new StringBuilder("WWCP/TA-2:");

            for (var i = 0; i < cbor.Length; i += 2)
            {
                var pair   = i + 1 < cbor.Length;
                var value  = pair ? cbor[i] << 8 | cbor[i + 1] : cbor[i];
                text.Append(alphabet[value % 45]).Append(alphabet[value / 45 % 45]);
                if (pair)
                    text.Append(alphabet[value / 2025]);
            }

            return text.ToString();

        }

        private static String QRCode(String                         id,
                                     IEnumerable<String>            urls,
                                     IEnumerable<CBORValue>?        keys    = null,
                                     params (String, CBORValue)[]   others)

            => QRCode(CBORValue.FromMap([
                          new KeyValuePair<CBORValue, CBORValue>(T("@id"),   T(id)),
                          new KeyValuePair<CBORValue, CBORValue>(T("urls"),  CBORValue.FromArray(urls.Select(T))),
                          new KeyValuePair<CBORValue, CBORValue>(T("keys"),  CBORValue.FromArray(keys ?? [ Key(0xaa) ])),
                          .. others.Select(other => new KeyValuePair<CBORValue, CBORValue>(T(other.Item1), other.Item2))
                      ]).ToByteArray(CBORWriterOptions.Canonical));

        /// <summary>The reason why it is refused, or the roaming network it names.</summary>
        private static String Outcome(String text)
        {
            try
            {
                return "taken as " + RoamingNetworkTrustAnchor.Parse(text).NetworkId;
            }
            catch (InvalidDataException e)
            {
                return e.Message;
            }
        }

        /// <summary>What is said of a URL in each form of a trust anchor: as its own, as a further one and in its QR code.</summary>
        private static String[] Forms(String url)
            => [
                   Outcome($"{url}?keys={KeyA}"),
                   Outcome($"{Mirror}?keys={KeyA}&alsoAt={Uri.EscapeDataString(url)}"),
                   Outcome(QRCode("rn1", [ Mirror, url ]))
               ];

        #endregion


        #region HostsEverybodyReadsAlike_AreTaken(Host)

        [TestCase("hub.example")]
        [TestCase("hub.example.")]
        [TestCase("xn--bcher-kva.example")]
        [TestCase("XN--Bcher-KVA.example:8443")]
        [TestCase("hub.example:1")]
        [TestCase("hub.example:65535")]
        [TestCase("127.0.0.1")]
        [TestCase("0.0.0.0")]
        [TestCase("255.255.255.255")]
        [TestCase("192.0.2.10:8443")]
        [TestCase("1.example")]
        [TestCase("192.0.2.01.example")]
        [TestCase("mirror.1a")]
        [TestCase("mirror.0xg")]
        [TestCase("mirror.x0")]
        [TestCase("0x.example")]
        [TestCase("[::ffff:192.0.2.1]")]
        [TestCase("[::FFFF:0.0.0.0]:8443")]
        [TestCase("[64:ff9b::255.255.255.255]")]
        [TestCase("[::1.2.3.4]")]
        [TestCase("[2001:db8::1]")]
        [TestCase("[2001:db8::1]:8443")]
        [TestCase("hub.example/bücher")]
        [TestCase("hub.example/b%C3%BCcher")]
        [TestCase("hub.example/a%20b%5C")]
        [TestCase("hub.example/@poi")]
        public void HostsEverybodyReadsAlike_AreTaken(String Host)
        {
            Assert.That(Forms($"https://{Host}/RNs/rn1"), Is.All.EqualTo("taken as rn1"));
        }

        #endregion

        #region MisleadingURLs_AreRefused(Host)

        // Not in ASCII, or percent-encoded.
        [TestCase("bücher.example")]
        [TestCase("BÜCHER.example:8443")]
        [TestCase("b%C3%BCcher.example")]
        [TestCase("%68ub.example")]
        [TestCase("\u212Aub.example")]
        [TestCase("hub\u3002example")]
        // User information: whoever reads it takes the first host for the one asked.
        [TestCase("user@mirror.example")]
        [TestCase("user:password@mirror.example")]
        [TestCase("@mirror.example")]
        [TestCase("hub.example@mirror.example")]
        [TestCase("hub.example%2F@mirror.example:8443")]
        [TestCase("a@b@mirror.example")]
        [TestCase("mirror.example\\@hub.example")]
        // No valid host or port.
        [TestCase("[fe80::1%25eth0]")]
        [TestCase("hub..example")]
        [TestCase(".hub.example")]
        [TestCase("hub.example..")]
        [TestCase("a_b.example")]
        [TestCase("-a.example")]
        [TestCase("")]
        [TestCase("2001:db8::1")]
        [TestCase("[2001:db8::1")]
        [TestCase("[2001:db8::1]x")]
        [TestCase("[1:2:3:4:5:6:7:8:9]")]
        [TestCase("[1::2::3]")]
        [TestCase("hub.example:")]
        [TestCase("hub.example:0")]
        [TestCase("hub.example:08443")]
        [TestCase("hub.example:65536")]
        [TestCase("hub.example:+80")]
        [TestCase("hub.example:8a")]
        // A number, and yet no IPv4 address.
        [TestCase("256.1.1.1")]
        [TestCase("256.1.1.1.")]
        [TestCase("192.0.2.01")]
        [TestCase("192.0.2.010:8443")]
        [TestCase("00.0.0.0")]
        [TestCase("192.0.2")]
        [TestCase("192.0.2.1.5")]
        [TestCase("3221225985")]
        [TestCase("0xc0000201")]
        [TestCase("192.0.2.0X1")]
        [TestCase("mirror.1")]
        [TestCase("0x")]
        [TestCase("mirror.0X.:8443")]
        // An IPv4 address within an IPv6 one, written otherwise.
        [TestCase("[::ffff:192.0.2.01]")]
        [TestCase("[::ffff:192.0.2.256]")]
        [TestCase("[::ffff:192.0.2]")]
        [TestCase("[::ffff:192.0.2.1.]")]
        [TestCase("[::ffff:192.0.2.0x1]")]
        [TestCase("[1.2.3.4::1.2.3.4]")]
        [TestCase("[::192.0.2.1:192.0.2.1]")]
        [TestCase("[1.2.3.4::1]")]
        [TestCase("[1.2.3.4]")]
        // White space, control characters and a backslash, wherever they are.
        [TestCase("hub.example/a b")]
        [TestCase("hub.example/a\nb")]
        [TestCase("hub.example/a\u0001b")]
        [TestCase("hub.example/a\u007Fb")]
        [TestCase("hub.example/a\u0085b")]
        [TestCase("hub.example/a\u00A0b")]
        [TestCase("hub.example/a\uFEFFb")]
        [TestCase("hub.example/a\\b")]
        [TestCase("hub.example: 80")]
        public void MisleadingURLs_AreRefused(String Host)
        {
            Assert.That(Forms($"https://{Host}/RNs/rn1"), Is.All.EqualTo("anchor-url"));
        }

        #endregion

        #region OnlyAbsoluteURLsOfTheWeb_AreTaken(URL)

        [TestCase("hub.example/RNs/rn1")]
        [TestCase("/RNs/rn1")]
        [TestCase("https:/hub.example/RNs/rn1")]
        [TestCase("ftp://hub.example/RNs/rn1")]
        [TestCase(" https://hub.example/RNs/rn1")]
        [TestCase("https://hub.example/RNs/rn1\n")]
        [TestCase("https://hub.example/RNs/rn1?a=b")]
        [TestCase("https://hub.example/RNs/rn1#a")]
        [TestCase(Mirror)]
        public void OnlyAbsoluteURLsOfTheWeb_AreTaken(String URL)
        {
            Assert.Multiple(() => {
                Assert.That(Outcome(QRCode("rn1", [ Mirror, URL ])),                                     Is.EqualTo("anchor-url"));
                Assert.That(Outcome($"{Mirror}?keys={KeyA}&alsoAt={Uri.EscapeDataString(URL)}"),         Is.EqualTo("anchor-url"));
            });
        }

        #endregion

        #region TheRoamingNetwork_IsTheOneOfEveryURL(Id, InURL, InFurtherURL, Taken)

        [TestCase("rn1",   "rn1",     "rn1",     true)]
        [TestCase("rn1",   "%72n1",   "rn1",     true)]
        [TestCase("rü",    "r%C3%BC", "r%c3%bc", true)]
        [TestCase("RN1",   "rn1",     "rn1",     false)]
        [TestCase(" rn1 ", "rn1",     "rn1",     false)]
        [TestCase("rn1",   "rn1",     "RN1",     false)]
        [TestCase("rn1",   "rn1",     "rn1%20",  false)]
        [TestCase("rn1 ",  "rn1%20",  "rn1%20",  false)]
        [TestCase("rn%1",  "rn%1",    "rn%1",    false)]
        [TestCase("rn%FF", "rn%FF",   "rn%FF",   false)]
        public void TheRoamingNetwork_IsTheOneOfEveryURL(String Id, String InURL, String InFurtherURL, Boolean Taken)
        {
            Assert.That(Outcome(QRCode(Id, [ $"https://hub.example/RNs/{InURL}", $"https://mirror.example/RNs/{InFurtherURL}" ])),
                        Is.EqualTo(Taken ? "taken as " + Id : "anchor-network"));
        }

        #endregion

        #region TheKeysAndTheirQuorum_AreGivenOnce()

        [Test]
        public void TheKeysAndTheirQuorum_AreGivenOnce()
        {

            var two = $"{Mirror}?keys={KeyA}%2C{KeyB}";

            Assert.Multiple(() => {

                Assert.That(RoamingNetworkTrustAnchor.Parse($" {two}&minConsensus=2\n").Keys,         Is.EquivalentTo(new[] { KeyA, KeyB }));
                Assert.That(RoamingNetworkTrustAnchor.Parse(two).MinConsensus,                        Is.EqualTo(1));
                Assert.That(RoamingNetworkTrustAnchor.Parse(two + "&minConsensus=2").MinConsensus,    Is.EqualTo(2));

                foreach (var quorum in new[] { "", "0", "3", "02", "-1", "1.0", "256", "1&minConsensus=1" })
                    Assert.That(Outcome(two + "&minConsensus=" + quorum), Is.EqualTo("anchor-threshold"), quorum);

                // Two keys of one holder are no quorum of two.
                Assert.That(Outcome($"{Mirror}?keys={KeyA};{KeyB}&minConsensus=2"),                   Is.EqualTo("anchor-threshold"));
                Assert.That(Outcome(QRCode("rn1", [ Mirror ], [ CBORValue.FromArray([ Key(0xaa), Key(0xbb) ]) ],
                                           ("minConsensus", CBORValue.FromInt64(2)))),                Is.EqualTo("anchor-threshold"));

                foreach (var keys in new[] { "", "&keys=", "?keys=", $"?keys={KeyA}&keys={KeyB}", $"?keys={KeyA},{KeyA}", $"?keys={KeyA},",
                                             $"?keys={KeyA.ToUpperInvariant()}", $"?keys={KeyA}%", $"?keys={KeyA[1..]}" })
                    Assert.That(Outcome(Mirror + keys), keys == "&keys=" ? Is.EqualTo("anchor-keys").Or.EqualTo("anchor-network") : Is.EqualTo("anchor-keys"), keys);

                foreach (var keys in new CBORValue[][] { [], [ T(KeyA) ], [ CBORValue.FromArray([]) ], [ Key(0xaa), Key(0xaa) ], [ CBORValue.FromBytes([ 1, 2 ]) ] })
                    Assert.That(Outcome(QRCode("rn1", [ Mirror ], keys)), Is.EqualTo("anchor-keys"));

            });

        }

        #endregion

        #region OnlyOneQRCodeOfATrustAnchor_IsRead()

        [Test]
        public void OnlyOneQRCodeOfATrustAnchor_IsRead()
        {

            var bytes = CBORValue.FromMap([
                            new KeyValuePair<CBORValue, CBORValue>(T("@id"),           T("rn1")),
                            new KeyValuePair<CBORValue, CBORValue>(T("urls"),          CBORValue.FromArray([ T(Mirror) ])),
                            new KeyValuePair<CBORValue, CBORValue>(T("keys"),          CBORValue.FromArray([ Key(0xaa), Key(0xbb) ])),
                            new KeyValuePair<CBORValue, CBORValue>(T("minConsensus"),  CBORValue.FromInt64(2))
                        ]).ToByteArray(CBORWriterOptions.Canonical);

            Assert.Multiple(() => {

                Assert.That(Outcome(QRCode(bytes)),                                                   Is.EqualTo("taken as rn1"));

                // Its minConsensus, the last value: 2 as 0x02, or as 0x1802.
                Assert.That(bytes[^1],                                                                Is.EqualTo(2));
                Assert.That(Outcome(QRCode([ .. bytes[..^1], 0x18, 0x02 ])),                          Is.EqualTo("anchor-cbor"));
                Assert.That(Outcome(QRCode([ .. bytes, 0x00 ])),                                      Is.EqualTo("anchor-cbor"));

                Assert.That(Outcome(QRCode("rn1", [ Mirror ], null, ("@context", T("https://example.org")))),  Is.EqualTo("anchor-context"));
                Assert.That(Outcome(QRCode("rn1", [ Mirror ], null, ("name",     T("One")))),         Is.EqualTo("anchor-text"));
                Assert.That(Outcome("WWCP/TA-2:?"),                                                   Is.EqualTo("anchor-base45"));
                Assert.That(Outcome("WWCP/TA-3:" + QRCode(bytes)[10..]),                              Is.EqualTo("anchor-format"));
                Assert.That(Outcome("malformed"),                                                     Is.EqualTo("anchor-format"));

            });

        }

        #endregion

        #region AKeyStatement_NamesTheHoldersOfTheTrustAnchor()

        /// <summary>
        /// The quorum counts the holders by the names a key statement gives them. So it must not split the holder of two keys.
        /// </summary>
        [Test]
        public void AKeyStatement_NamesTheHoldersOfTheTrustAnchor()
        {

            var one = RoamingNetworkTrustAnchor.Parse($"{Mirror}?keys={KeyA};{KeyB}");
            var two = RoamingNetworkTrustAnchor.Parse($"{Mirror}?keys={KeyA},{KeyB}");

            Assert.Multiple(() => {
                Assert.That(one.NamesTheSameHolders([ (KeyA, "Alice"), (KeyB, "Alice") ]),                          Is.True);
                Assert.That(one.NamesTheSameHolders([ (KeyA, "Alice"), (KeyB, "Bob")   ]),                          Is.False);
                Assert.That(two.NamesTheSameHolders([ (KeyA, "Alice"), (KeyB, "Bob"), (new String('c', 64), "Bob") ]),  Is.True);
                Assert.That(two.NamesTheSameHolders([ (KeyA, "Alice"), (KeyB, "Alice") ]),                          Is.False);
            });

        }

        #endregion

    }

}
