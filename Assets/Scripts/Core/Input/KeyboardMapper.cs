using System.Collections.Generic;
using UnityEngine;

namespace Bendrunner.Core.Input
{
    /// <summary>Basilan tuslari InputCommand'a esler: ok tuslari ve WASD ayni komutu verir.</summary>
    public static class KeyboardMapper
    {
        public static InputCommand Map(KeyCode key)
        {
            switch (key)
            {
                case KeyCode.LeftArrow:
                case KeyCode.A:
                    return InputCommand.LaneLeft;
                case KeyCode.RightArrow:
                case KeyCode.D:
                    return InputCommand.LaneRight;
                case KeyCode.UpArrow:
                case KeyCode.W:
                case KeyCode.Space:
                    return InputCommand.Jump;
                case KeyCode.DownArrow:
                case KeyCode.S:
                    return InputCommand.Slide;
                case KeyCode.E: // bosta tus: cift dokunmanin klavye karsiligi
                    return InputCommand.UsePowerUp;
                default:
                    return InputCommand.None;
            }
        }

        /// <summary>
        /// Karede basilan tuslari sirayla esler; eslesmeyenler atlanir. output once temizlenir
        /// (her karede yeniden kullanilsin diye, GC yok).
        /// </summary>
        public static void Map(IReadOnlyList<KeyCode> pressedThisFrame, List<InputCommand> output)
        {
            output.Clear();
            for (int i = 0; i < pressedThisFrame.Count; i++)
            {
                InputCommand c = Map(pressedThisFrame[i]);
                if (c != InputCommand.None) output.Add(c);
            }
        }
    }
}
