using System;

namespace Demo.Attributes
{
    [AttributeUsage(AttributeTargets.Method)]
    public class MetaPhactoryResponseAttribute : Attribute
    {
        public string SchemaName { get; }
        public MetaPhactoryResponseAttribute(string schemaName) => SchemaName = schemaName;
    }
}
