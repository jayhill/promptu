using System;
using System.Collections.Generic;
using System.Text;
using System.Xml;
using System.IO;

namespace ZachJohnson.Promptu
{
    internal sealed class LastModifiedDictionary
    {
        private readonly FileSystemFile file;
        private readonly Dictionary<string, DateTime> entries = new();

        public LastModifiedDictionary(FileSystemFile file)
        {
            this.file = file;
        }

        public void Save()
        {
            IconCache.Try("saving favicon metadata", () =>
            {
                lock (entries) SaveCore();
            });
        }

        private void SaveCore()
        {
            XmlDocument document = new XmlDocument();
            XmlNode rootNode = document.CreateElement("Items");

            foreach (KeyValuePair<string, DateTime> entry in entries)
            {
                XmlNode node = document.CreateElement("Item");
                node.Attributes.Append(XmlUtilities.CreateAttribute("id", entry.Key, document));
                node.Attributes.Append(XmlUtilities.CreateAttribute("lastModified", entry.Value.ToBinary(), document));
                rootNode.AppendChild(node);
            }

            document.AppendChild(rootNode);
            IconCache.Replace(file, document.Save);
        }

        public void Set(string key, DateTime value)
        {
            lock (entries) entries[key] = value;
        }

        public void Remove(string key)
        {
            lock (entries) entries.Remove(key);
        }

        public bool TryGetValue(string key, out DateTime value)
        {
            lock (entries) return entries.TryGetValue(key, out value);
        }

        public void Reload()
        {
            IconCache.Try("reading favicon metadata", () =>
            {
                lock (entries) ReloadCore();
            });
        }

        private void ReloadCore()
        {
            Dictionary<string, DateTime> newValues = new Dictionary<string, DateTime>();

            try
            {
                XmlDocument document = new XmlDocument();
                document.Load(this.file);

                foreach (XmlNode root in document.ChildNodes)
                {
                    if (root.Name.ToUpperInvariant() == "ITEMS")
                    {
                        foreach (XmlNode child in root.ChildNodes)
                        {
                            if (child.Name.ToUpperInvariant() == "ITEM")
                            {
                                string id = null;
                                DateTime? lastModified = null;

                                foreach (XmlAttribute attribute in child.Attributes)
                                {
                                    switch (attribute.Name.ToUpperInvariant())
                                    {
                                        case "ID":
                                            id = attribute.Value;
                                            break;
                                        case "LASTMODIFIED":
                                            try
                                            {
                                                lastModified = DateTime.FromBinary(Convert.ToInt64(attribute.Value));
                                            }
                                            catch (OverflowException)
                                            {
                                            }
                                            catch (FormatException)
                                            {
                                            }
                                            catch (ArgumentException)
                                            {
                                                // DateTime.FromBinary rejects some valid Int64 values.
                                            }

                                            break;
                                        default:
                                            break;
                                    }
                                }

                                if (id != null && lastModified != null && !newValues.ContainsKey(id))
                                {
                                    newValues.Add(id, lastModified.Value);
                                }
                            }
                        }
                    }
                }
            }
            catch (XmlException)
            {
            }
            catch (IOException)
            {
            }

            this.entries.Clear();
            foreach (var entry in newValues)
            {
                this.entries.Add(entry.Key, entry.Value);
            }
        }
    }
}
