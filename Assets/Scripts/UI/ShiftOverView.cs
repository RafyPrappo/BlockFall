using UnityEngine;
using UnityEngine.UI;
namespace BlockFall.UI
{
    /// <summary>Shift Over stat table view (legacy Text; project has no
    /// TMP font assets). GameHUD owns panel/buttons, this owns rows.</summary>
    public class ShiftOverView : MonoBehaviour
    {
        public Text[] Values { get; private set; }
        public static readonly string[] Labels =
            {"Score","Gears","Stage reached","Survived","Deliveries",
             "Best combo","Catches","Headbutts","Near misses"};
        public void Bind(Text[] values){ Values=values; }
        public void Show(string[] values)
        {
            if(Values==null||values==null) return;
            for(int i=0;i<Values.Length && i<values.Length;i++)
                if(Values[i]!=null) Values[i].text=values[i];
        }
    }
}
