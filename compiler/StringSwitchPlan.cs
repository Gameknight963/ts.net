using System.Globalization;
using System.Text;
using static Tsnet.Compiler.CompilerFunctions;
namespace Tsnet.Compiler;

// Shared source encoding and switch decisions, independent of either writer.
internal static class CompilerText
{
    internal static string Read(int id, Compiler c)
    {
        byte[] bytes = new byte[text_size(id,c)];
        for(int i=0;i<bytes.Length;i++)bytes[i]=text_byte(id,i,c);
        var result=new StringBuilder();int start=0;
        for(int i=0;i+2<bytes.Length;i++) {
            if(bytes[i]!=0xed||bytes[i+1]<0xa0||bytes[i+1]>0xbf||(bytes[i+2]&0xc0)!=0x80)continue;
            result.Append(Encoding.UTF8.GetString(bytes,start,i-start));
            result.Append((char)(((bytes[i]&15)<<12)|((bytes[i+1]&63)<<6)|(bytes[i+2]&63)));
            i+=2;start=i+1;
        }
        return result.Append(Encoding.UTF8.GetString(bytes,start,bytes.Length-start)).ToString();
    }
    internal static string Literal(string value)=>"\""+string.Concat(value.Select(ch=>ch is >= ' ' and <= '~' && ch is not ('"' or '\\') ? ch.ToString() : "\\u"+((int)ch).ToString("x4",CultureInfo.InvariantCulture)))+"\"";
}
internal sealed record StringSwitchCase(string Value,int Clause,int Ordinal);
internal sealed record StringSwitchPlan(int Node, List<StringSwitchCase> Cases)
{
    internal static StringSwitchPlan TryCreate(int entry,Compiler c)
    {
        Node node=get_node(entry,c);if(node.kind!=NodeKind.Switch)return null;
        var cases=new List<StringSwitchCase>();var seen=new HashSet<string>(StringComparer.Ordinal);int ordinal=0;
        for(int clause=node.children;clause!=0;clause=get_node(clause,c).next,ordinal++) {
            int value=get_node(clause,c).left;if(value==0)continue;
            Node literal=get_node(value,c);if(literal.kind!=NodeKind.String)return null;
            string text=CompilerText.Read(get_token(literal.token,c).text,c);
            if(seen.Add(text))cases.Add(new(text,clause,ordinal));
        }
        return cases.Count==0?null:new(entry,cases);
    }
    internal string MethodSource()=>"public static int Dispatch"+Node+"(object value) => value switch {"+
        string.Join(",",Cases.Select(item=>CompilerText.Literal(item.Value)+" => "+item.Ordinal))+", _ => -1 };\n";
}
