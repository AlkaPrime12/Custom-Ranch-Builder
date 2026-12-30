using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
namespace SlimeCorralSpawn
{
    internal static class BuilderLog
    {
        // Keep external exception text, paths, IDs and user names intact.
        static readonly string[][] labels=LoadLabels();
        static string[][] LoadLabels(){
            using var stream=typeof(BuilderLog).Assembly.GetManifestResourceStream("CRB.LogTranslations");
            if(stream==null)return Array.Empty<string[]>();
            using var reader=new StreamReader(stream,Encoding.UTF8);
            reader.ReadLine(); // language headers
            var rows=new List<string[]>();
            while(reader.ReadLine() is string line){
                var fields=new List<string>();
                var field=new StringBuilder();
                bool quoted=false;
                for(int i=0;i<line.Length;i++){
                    char ch=line[i];
                    if(ch=='"'){
                        if(quoted && i+1<line.Length && line[i+1]=='"'){field.Append('"');i++;}
                        else quoted=!quoted;
                    }else if(ch==',' && !quoted){fields.Add(field.ToString());field.Clear();}
                    else field.Append(ch);
                }
                fields.Add(field.ToString());
                if(fields.Count==6)rows.Add(fields.ToArray());
            }
            return rows.ToArray();
        }
        internal static string Text(string message){
            if(string.IsNullOrEmpty(message))return message;
            int lang=(int)Loc.Current;
            foreach(var row in labels){
                if(row.Length!=6)continue;
                message=message.Replace(row[0],row[lang],StringComparison.Ordinal);
                if(lang==0 && row[1]!=row[0])message=message.Replace(row[1],row[0],StringComparison.Ordinal);
            }
            return message;
        }
    }
}
