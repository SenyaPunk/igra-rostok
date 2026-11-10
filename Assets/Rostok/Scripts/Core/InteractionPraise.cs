using System;
namespace Rostok.Core
{
    public sealed class InteractionPraise
    {
        static readonly string[] Phrases={"Ровно","Аккуратно","Точно в полосу","Отлично держишь","Плавно","Чётко","Хорошая точность","Без лишнего усилия"};
        readonly Random _random;int _last=-1;
        public InteractionPraise(int? seed=null) { _random=seed.HasValue?new Random(seed.Value):new Random(); }
        public string Next() {
            int pick=_random.Next(_last<0?Phrases.Length:Phrases.Length-1);
            if(_last>=0&&pick>=_last)pick++;
            _last=pick;return Phrases[pick];
        }
    }
}
