/*
 * Copyright (c) 2018-2026 GraphDefined GmbH <achim.friedland@graphdefined.com>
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

using Newtonsoft.Json.Linq;

using org.GraphDefined.Vanaheimr.Illias;

#endregion

namespace cloud.charging.open.chargy.Formats.QIDigital
{

    /// <summary>
    /// A binary file carried inside the certificate.
    /// </summary>
    public class ByteData(String                FileName,
                          String                MimeType,
                          String                DataBase64,
                          I18NString?           Name         = null,
                          RichContent?          Description  = null,
                          String?               Id           = null,
                          IEnumerable<String>?  RefIds       = null,
                          String?               RefType      = null)

        : ADCCElement(Id, RefIds, RefType)

    {

        /// <summary>
        /// The name of the file.
        /// </summary>
        public String        FileName       { get; } = FileName;

        /// <summary>
        /// The media type of the file.
        /// </summary>
        public String        MimeType       { get; } = MimeType;

        /// <summary>
        /// The contents of the file, base64 encoded.
        /// </summary>
        public String        DataBase64     { get; } = DataBase64;

        /// <summary>
        /// An optional name.
        /// </summary>
        public I18NString?   Name           { get; } = Name;

        /// <summary>
        /// An optional description.
        /// </summary>
        public RichContent?  Description    { get; } = Description;

        /// <summary>
        /// Read a file out of its JSON.
        /// </summary>
        public static ByteData Parse(JObject JSON)

            => new (
                   DCC.Text (JSON, "fileName")   ?? "",
                   DCC.Text (JSON, "mimeType")   ?? "",
                   DCC.Text (JSON, "dataBase64") ?? "",
                   DCC.I18N (JSON, "name"),
                   DCC.Object(JSON, "description") is JObject description ? RichContent.Parse(description) : null,
                   DCC.Text (JSON, "id"),
                   DCC.Texts(JSON, "refId"),
                   DCC.Text (JSON, "refType")
               );

        /// <summary>
        /// Return a JSON representation of this file.
        /// </summary>
        public override JObject ToJSON()
        {

            var json = new JObject(
                           new JProperty("fileName",    FileName),
                           new JProperty("mimeType",    MimeType),
                           new JProperty("dataBase64",  DataBase64)
                       );

            DCC.AddIfSet(json, "name",         Name);
            DCC.AddIfSet(json, "description",  Description);

            return WithIdentification(json);

        }

    }

}
