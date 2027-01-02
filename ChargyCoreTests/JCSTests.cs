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


#region Usings

using System.Globalization;
using System.Numerics;
using System.Text;

using Newtonsoft.Json.Linq;

using cloud.charging.open.chargy.Crypto;

using NUnit.Framework;

#endregion

namespace cloud.charging.open.chargy.tests
{

    /// <summary>
    /// The JSON Canonicalization Scheme of RFC 8785, as "CanonicalJSON.test.ts" of
    /// ChargyCore.TS expects it, with the numbers of Appendix B of the RFC.
    /// </summary>
    [TestFixture]
    public class JCSTests
    {

        #region Objects_AreSortedByUTF16CodeUnits_ArraysKeepTheirOrder()

        [Test]
        public void Objects_AreSortedByUTF16CodeUnits_ArraysKeepTheirOrder()
        {

            // U+1F600 begins with D83D and comes before U+FB33.
            Assert.That(
                JCS.Serialize(JObject.Parse("""{ "\uFB33": 1, "\uD83D\uDE00": 2, "€": 3, "ö": 4, "a": [ { "z": 1, "a": 2 }, "text", null, false ], "Z": 6, "10": 7, "9": 8, "": 9 }""")),
                Is.EqualTo("{\"\":9,\"10\":7,\"9\":8,\"Z\":6,\"a\":[{\"a\":2,\"z\":1},\"text\",null,false],\"ö\":4,\"€\":3,\"\U0001F600\":2,\"\uFB33\":1}")
            );

        }

        #endregion

        #region OnlyQuotesBackslashesAndControlCharacters_AreEscaped(Text, Expected)

        [TestCase("\"\\/<>&'+`",                    "\\\"\\\\/<>&'+`")]
        [TestCase("\b\t\n\f\r",                     "\\b\\t\\n\\f\\r")]
        [TestCase("\u0000\u000B\u001F",             "\\u0000\\u000b\\u001f")]
        [TestCase("\u007F\u0080\u009F",             "\u007F\u0080\u009F")]
        [TestCase("10\u00A0kWh 10\u202FkWh",        "10\u00A0kWh 10\u202FkWh")]
        [TestCase("\u00AD\u1680\u2003\u2028\u2029", "\u00AD\u1680\u2003\u2028\u2029")]
        [TestCase("\u3000\uE000\uFEFF\u0378\uFFFE", "\u3000\uE000\uFEFF\u0378\uFFFE")]
        [TestCase("Ladesäule ☀ \U0001F50B 充电",      "Ladesäule ☀ \U0001F50B 充电")]
        public void OnlyQuotesBackslashesAndControlCharacters_AreEscaped(String Text, String Expected)
        {

            using (Assert.EnterMultipleScope())
            {
                Assert.That(JCS.Serialize  (new JValue(Text)),           Is.EqualTo($"\"{Expected}\""));
                Assert.That(JCS.Serialize  (new JObject { [Text] = 1 }), Is.EqualTo($"{{\"{Expected}\":1}}"));
                Assert.That(JCS.ToUTF8Bytes(new JValue(Text)),           Is.EqualTo(Encoding.UTF8.GetBytes($"\"{Expected}\"")));
            }

        }

        #endregion

        #region AnUnpairedSurrogate_IsWrittenAsItsEscape()

        /// <summary>
        /// Not as U+FFFD, or two different texts would have the same signature. Not a
        /// TestCase: the compiler writes the arguments of an attribute as UTF-8.
        /// </summary>
        [Test]
        public void AnUnpairedSurrogate_IsWrittenAsItsEscape()
        {

            using (Assert.EnterMultipleScope())
            {
                Assert.That(JCS.Serialize(new JValue("\uD83D")),                         Is.EqualTo("\"\\ud83d\""));
                Assert.That(JCS.Serialize(new JValue("a\uDE00b\uD83D\uD83D\uDE00")),     Is.EqualTo("\"a\\ude00b\\ud83d\U0001F600\""));
                Assert.That(JCS.Serialize(new JObject { ["\uDE00"] = 1 }),               Is.EqualTo("{\"\\ude00\":1}"));
            }

        }

        #endregion

        #region Numbers_AreWrittenAsRFC8785AppendixBDoes(Bits, Expected)

        [TestCase(0x0000000000000000UL, "0")]
        [TestCase(0x8000000000000000UL, "0")]
        [TestCase(0x0000000000000001UL, "5e-324")]
        [TestCase(0x8000000000000001UL, "-5e-324")]
        [TestCase(0x7fefffffffffffffUL, "1.7976931348623157e+308")]
        [TestCase(0xffefffffffffffffUL, "-1.7976931348623157e+308")]
        [TestCase(0x4340000000000000UL, "9007199254740992")]
        [TestCase(0xc340000000000000UL, "-9007199254740992")]
        [TestCase(0x4430000000000000UL, "295147905179352830000")]
        [TestCase(0x44b52d02c7e14af5UL, "9.999999999999997e+22")]
        [TestCase(0x44b52d02c7e14af6UL, "1e+23")]
        [TestCase(0x44b52d02c7e14af7UL, "1.0000000000000001e+23")]
        [TestCase(0x444b1ae4d6e2ef4eUL, "999999999999999700000")]
        [TestCase(0x444b1ae4d6e2ef4fUL, "999999999999999900000")]
        [TestCase(0x444b1ae4d6e2ef50UL, "1e+21")]
        [TestCase(0x3eb0c6f7a0b5ed8cUL, "9.999999999999997e-7")]
        [TestCase(0x3eb0c6f7a0b5ed8dUL, "0.000001")]
        [TestCase(0x41b3de4355555553UL, "333333333.3333332")]
        [TestCase(0x41b3de4355555554UL, "333333333.33333325")]
        [TestCase(0x41b3de4355555555UL, "333333333.3333333")]
        [TestCase(0x41b3de4355555556UL, "333333333.3333334")]
        [TestCase(0x41b3de4355555557UL, "333333333.33333343")]
        [TestCase(0xbecbf647612f3696UL, "-0.0000033333333333333333")]
        [TestCase(0x43143ff3c1cb0959UL, "1424953923781206.2")]
        public void Numbers_AreWrittenAsRFC8785AppendixBDoes(UInt64 Bits, String Expected)

            => Assert.That(JCS.Serialize(new JValue(BitConverter.UInt64BitsToDouble(Bits))), Is.EqualTo(Expected));

        #endregion

        #region TheTypeThatHoldsANumber_DoesNotMatter()

        /// <summary>
        /// A number is an IEEE 754 double, however it is written or held.
        /// </summary>
        [Test]
        public void TheTypeThatHoldsANumber_DoesNotMatter()
        {

            using (Assert.EnterMultipleScope())
            {
                Assert.That(JCS.Serialize(new JArray(1, 1.0, 1.50m, 0.00m, -0.0, 100m, 0.0000001m, 1e3)),                 Is.EqualTo("[1,1,1.5,0,0,100,1e-7,1000]"));
                Assert.That(JCS.Serialize(new JValue(BigInteger.Parse("18446744073709551615", CultureInfo.InvariantCulture))), Is.EqualTo("18446744073709552000"));
                Assert.That(JCS.Serialize(new JValue(9007199254740993L)),                                                 Is.EqualTo("9007199254740992"));
            }

        }

        #endregion

        #region WhatIsNoJSON_IsRefused()

        [Test]
        public void WhatIsNoJSON_IsRefused()
        {

            foreach (var value in new JToken[] { new JValue(Double.NaN), new JValue(Double.PositiveInfinity), JValue.CreateUndefined(), new JRaw("{ }"), JValue.CreateComment("") })
                Assert.That(() => JCS.Serialize(new JArray(value)), Throws.TypeOf<NotSupportedException>(), value.Type.ToString());

        }

        #endregion

        #region Timestamps_StayAsTheyWereWritten()

        [Test]
        public void Timestamps_StayAsTheyWereWritten()

            => Assert.That(JCS.Serialize(ChargyLib.ParseJSON("""{ "validUntil": "2026-12-31T23:59:59Z", "created": "2026-06-07T02:30:00.123+02:00" }""")),
                           Is.EqualTo("""{"created":"2026-06-07T02:30:00.123+02:00","validUntil":"2026-12-31T23:59:59Z"}"""));

        #endregion

        #region AMessageSignedByChargyCoreTS_IsValid(Message)

        /// <summary>
        /// Signed by ChargyCore.TS df4a8aa with a throwaway key: signJSONMessage().
        /// </summary>
        [TestCase("""{"text":"Ladepark \u2600 \ud83d\udd0b, 10\u00a0kWh\u2028\u001f\u007f\ue000","\ud83d\udd0b":"\ufeff","signatures":[{"algorithm":"Ed25519","publicKeyEncoding":"raw","signatureEncoding":"raw","publicKey":"hOxeGswEPKhQuNUjc7MaiIcMC33R6NiLvzTelbDzY9w=","publicKeyHEX":"84ec5e1acc043ca850b8d52373b31a88870c0b7dd1e8d88bbf34de95b0f363dc","signature":"piWzo5dHC+yKAQAkjO7Gn8TjPGJt7JVxnHVXqbrUBYFYUqdiAFB8TVPa5bGag3kxrm1Fq+SDafDI6iJ36QoyCQ==","signatureHEX":"a625b3a397470bec8a0100248ceec69fc4e33c626dec95719c7557a9bad405815852a76200507c4d53dae5b19a837931ae6d45abe48369f0c8ea2277e90a3209"}]}""")]
        [TestCase("""{"text":"numbers","values":[1e-7,-1.25e-9,1e+21,9007199254740992,1.5],"signatures":[{"algorithm":"Ed25519","publicKeyEncoding":"raw","signatureEncoding":"raw","publicKey":"hOxeGswEPKhQuNUjc7MaiIcMC33R6NiLvzTelbDzY9w=","publicKeyHEX":"84ec5e1acc043ca850b8d52373b31a88870c0b7dd1e8d88bbf34de95b0f363dc","signature":"QUftWJmAfMwEmV8xS2UfGYjvPb35WZouISiWXrOwyBhg80F7l+XbgSMVGmrBJHDtIQdvT+wsSBNzQkqelbCMAQ==","signatureHEX":"4147ed5899807ccc04995f314b651f1988ef3dbdf9599a2e2128965eb3b0c81860f3417b97e5db8123151a6ac12470ed21076f4fec2c481373424a9e95b08c01"}]}""")]
        public void AMessageSignedByChargyCoreTS_IsValid(String Message)
        {

            var message  = ChargyLib.ParseJSON(Message);
            var altered  = (JObject) message.DeepClone();
            altered["text"] = altered["text"]!.Value<String>() + " ";

            using (Assert.EnterMultipleScope())
            {
                Assert.That(CryptoUtils.VerifyMessage(message), Is.True);
                Assert.That(CryptoUtils.VerifyMessage(altered), Is.False);
            }

        }

        #endregion

        #region AMessageWithAnUnpairedSurrogate_IsNotValid()

        /// <summary>
        /// RFC 8785 does not allow such a text. ChargyCore.TS signs it nevertheless, as
        /// here. ChargyCore.RS can not read it, and the JSON reader of this port makes
        /// U+FFFD of it, which is not what was signed.
        /// </summary>
        [Test]
        public void AMessageWithAnUnpairedSurrogate_IsNotValid()

            => Assert.That(CryptoUtils.VerifyMessage(ChargyLib.ParseJSON("""{"text":"lone \ud83d","signatures":[{"algorithm":"Ed25519","publicKeyEncoding":"raw","signatureEncoding":"raw","publicKey":"hOxeGswEPKhQuNUjc7MaiIcMC33R6NiLvzTelbDzY9w=","publicKeyHEX":"84ec5e1acc043ca850b8d52373b31a88870c0b7dd1e8d88bbf34de95b0f363dc","signature":"ogGtaarrMLyeTuON/UJ5awmSc+PgLBrkCez4q6xK+Lmlmedl/rO/5zij1HkKl8+gEhZ+bMIYidoj0CaRAO9fCA==","signatureHEX":"a201ad69aaeb30bc9e4ee38dfd42796b099273e3e02c1ae409ecf8abac4af8b9a599e765feb3bfe738a3d4790a97cfa012167e6cc21889da23d0269100ef5f08"}]}""")), Is.False);

        #endregion

    }

}
