using UnityEngine;

namespace Bendrunner.Vfx
{
    /// <summary>
    /// Cift coin "x2" isaretleri: sabit havuz (Capacity sprite, kurulumda yaratilir; sonra yeni nesne yok).
    /// Hareket: yukari ilk hiz + surtunme (v' = -drag v), saydamlik ustel soner (a' = -omega a); sure yok.
    /// Kameraya donuk. ReducedMotion: yerinde belirir, yalniz saydamlik soner (hareket yok).
    /// </summary>
    public sealed class FloatMarks
    {
        public const int Capacity = 6;
        public const float RiseSpeed = 2.4f;   // m/sn
        public const float Drag = 2.6f;        // 1/sn: ~0,9 m yukselir
        public const float FadeOmega = 1.6f;   // 1/sn (yari omur ~0,43 sn)
        public const float HiddenAlpha = 0.03f;

        private sealed class Mark
        {
            public Transform T;
            public SpriteRenderer R;
            public Vector3 Velocity;
            public float Alpha;
            public bool Active;
        }

        private readonly Mark[] _marks = new Mark[Capacity];
        private int _next;

        public bool ReducedMotion { get; set; }

        public FloatMarks(Transform parent)
        {
            var root = new GameObject("FloatMarks").transform;
            root.SetParent(parent, false);
            for (int i = 0; i < Capacity; i++)
            {
                var go = new GameObject("x2_" + i);
                go.transform.SetParent(root, false);
                var r = go.AddComponent<SpriteRenderer>();
                r.sprite = VfxSprites.X2();
                r.sharedMaterial = VfxSprites.SpriteMaterial;
                r.sortingOrder = 20;
                r.enabled = false;
                _marks[i] = new Mark { T = go.transform, R = r };
            }
        }

        public int ActiveCount
        {
            get
            {
                int n = 0;
                foreach (Mark m in _marks) if (m.Active) n++;
                return n;
            }
        }

        /// <summary>Isaret cikar (havuz doluysa en eskisinin yerine). worldSpeed: kosucuyla birlikte ilerlesin diye.</summary>
        public void Spawn(Vector3 pos, float worldSpeed)
        {
            Mark m = _marks[_next];
            _next = (_next + 1) % Capacity;
            m.Active = true;
            m.Alpha = 1f;
            m.T.position = pos;
            m.Velocity = ReducedMotion ? Vector3.zero : new Vector3(0f, RiseSpeed, worldSpeed);
            m.R.enabled = true;
            m.R.color = Color.white;
        }

        public void Tick(float dt, Camera cam, float worldSpeed)
        {
            if (!(dt > 0f)) return;
            Quaternion face = cam != null ? cam.transform.rotation : Quaternion.identity;
            float fade = Mathf.Exp(-FadeOmega * dt);
            float drag = Mathf.Exp(-Drag * dt);
            foreach (Mark m in _marks)
            {
                if (!m.Active) continue;
                if (!ReducedMotion)
                {
                    // Dikey hiz surtunmeyle soner; ileri hiz kosucuyu izler (isaret Pufo'nun yaninda kalir).
                    m.Velocity = new Vector3(0f, m.Velocity.y * drag, worldSpeed);
                    m.T.position += m.Velocity * dt;
                }
                m.Alpha *= fade;
                m.T.rotation = face;
                m.R.color = new Color(1f, 1f, 1f, m.Alpha);
                if (m.Alpha < HiddenAlpha)
                {
                    m.Active = false;
                    m.R.enabled = false;
                }
            }
        }

        public void Clear()
        {
            foreach (Mark m in _marks)
            {
                m.Active = false;
                m.R.enabled = false;
            }
        }
    }
}
