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

using System.Xml;
using System.Xml.Linq;

#endregion

namespace cloud.charging.open.chargy.IO
{

    /// <summary>
    /// Refuses XML that is nested too deeply, or has too many attributes, before a
    /// document is built from it: the time for building one grows with the square
    /// of its depth.
    /// </summary>
    internal static class XMLLimits
    {

        /// <summary>
        /// How many elements may be open at the same time. The deepest of the
        /// formats needs about ten.
        /// </summary>
        public const Int32 MaxDepth       = 100;

        /// <summary>
        /// How many attributes an element may have, its namespaces included.
        /// </summary>
        public const Int32 MaxAttributes  = 128;

        /// <summary>
        /// Read an XML document within these limits.
        /// </summary>
        /// <param name="Text">An XML document.</param>
        /// <param name="Settings">How to read it, by default as XDocument.Parse does.</param>
        /// <param name="MaxDepth">How many elements may be open at the same time.</param>
        /// <exception cref="XmlException">When the text is not well-formed or exceeds a limit.</exception>
        public static XDocument Load(String              Text,
                                     XmlReaderSettings?  Settings   = null,
                                     Int32               MaxDepth   = XMLLimits.MaxDepth)
        {

            Settings ??= new XmlReaderSettings {
                             DtdProcessing              = DtdProcessing.Parse,
                             MaxCharactersFromEntities  = 10_000_000,
                             XmlResolver                = null
                         };

            // The same parser reads the text twice, so both see the same elements.
            using (var reader = XmlReader.Create(new StringReader(Text), Settings))
                while (reader.Read())
                    if (reader.NodeType == XmlNodeType.Element)
                    {

                        if (reader.Depth >= MaxDepth && !reader.IsEmptyElement)
                            throw new XmlException($"XML elements nested deeper than {MaxDepth} levels");

                        if (reader.AttributeCount > MaxAttributes)
                            throw new XmlException($"An XML element has more than {MaxAttributes} attributes");

                    }

            using var source = XmlReader.Create(new StringReader(Text), Settings);

            return XDocument.Load(source, LoadOptions.PreserveWhitespace);

        }

    }

}
