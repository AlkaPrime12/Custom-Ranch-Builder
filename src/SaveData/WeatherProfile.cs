using System.Collections.Generic;
using System.IO;

namespace SlimeCorralSpawn.SaveData
{
    public sealed record WeatherEdit(int Intensity=100, int Bolt=-1, string Slime=null, int Rain=-1, int Puddle=-1)
    {
        public int Lens {get;init;}=-1;
        // Older world DLLs omit the tints. Preserve native colors, including when black is a valid choice.
        [System.Text.Json.Serialization.JsonConstructor]
        public WeatherEdit() : this(100) { }
    }
    public sealed class WeatherProfile
    {
        public string Active {get;set;}
        public Dictionary<string,WeatherEdit> Events {get;set;}=new();
        public WeatherProfile Snapshot()
        {
            Validate();
            return new WeatherProfile { Active=Active, Events=new(Events) };
        }
        public void Validate()
        {
            if(Events==null||Events.Count>256||Active?.Length>256||(Active!=null&&!Events.ContainsKey(Active)))
                throw new InvalidDataException("Clima inválido");
            foreach(var (id,edit) in Events)
                if(id.Length is 0 or >256||edit==null||edit.Intensity is <1 or >100||
                   edit.Bolt is < -1 or >0xffffff||edit.Rain is < -1 or >0xffffff||
                   edit.Puddle is < -1 or >0xffffff||edit.Lens is < -1 or >0xffffff||edit.Slime?.Length>256)
                    throw new InvalidDataException("Evento inválido");
        }
    }
}
