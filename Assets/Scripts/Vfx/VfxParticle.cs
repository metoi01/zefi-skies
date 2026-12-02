using Bendrunner.Core.Motion;
using UnityEngine;

namespace Bendrunner.Vfx
{
    public enum VfxKind { Square, Streak }

    /// <summary>
    /// Havuzdaki tek quad'in durumu. Omur sayaci YOK: boyut "Fade" yayinin degeridir (1 -> 0, ustel soner);
    /// ic piksel boyu 1'in altina inince QuadPool havuza geri verir. Yer degistirme: yercekimi + surtunme.
    /// </summary>
    public sealed class VfxParticle
    {
        public Transform T;
        public MeshRenderer R;
        public MaterialPropertyBlock Mpb;
        public readonly Spring Fade = new Spring(1f, 1f, 2f);

        public VfxKind Kind;
        public int Tag;
        public Color32 Color;

        public Vector3 Pos;
        public Vector3 Vel;
        /// <summary>m/sn^2 (negatif = asagi).</summary>
        public float Gravity;
        /// <summary>1/sn: hiz exp(-Drag*dt) ile soner.</summary>
        public float Drag;

        /// <summary>Square: ic piksel boyu (baslangic). Streak: kalinlik (ic piksel).</summary>
        public float SizePx;
        /// <summary>Streak: dunya boyu (m), Fade ile kisalir.</summary>
        public float LengthM;
        public Vector3 Axis;

        /// <summary>Son karede uygulanan ic piksel boyu (test/izleme).</summary>
        public float LastPx;
    }
}
