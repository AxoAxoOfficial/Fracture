using UnityEngine;
using UnityEngine.InputSystem;

namespace Fracture
{
    public class CameraRigSystem
    {
        public const float DefaultYaw = 0.64f;
        public const float DefaultPitch = 0.85f;
        public const float DefaultDistance = 84f;
        public static readonly Vector2 DefaultTarget = new Vector2(0.5f, 0.2f);

        public float yaw = DefaultYaw, desiredYaw = DefaultYaw;
        public float pitch = DefaultPitch, desiredPitch = DefaultPitch;
        public float distance = DefaultDistance, desiredDistance = DefaultDistance;
        public float focusY = 0.45f;
        public Vector2 target = DefaultTarget;
        public Vector2 desiredTarget = DefaultTarget;
        public Vector2 panVelocity;

        public const float MinDistance = 8.5f;
        public const float MaxDistance = 950f;
        public const float MinPitch = 0.2f;
        public const float MaxPitch = 1.46f;

        public float shake;
        public float time;

        public Camera cam;

        // third-person chase camera for the Lancet
        public bool chaseActive;
        public float chaseDist = 8.4f;
        Vector3 chasePos, chaseFwd = Vector3.forward;
        Vector3 chaseCamPos, chaseLookPos;
        float chaseBlend;
        bool chaseInit;

        public float ChaseBlend { get { return chaseBlend; } }

        // свободный полёт для осмотра карты: мышь — обзор, WASD — движение, E/Q — высота, Shift — ускорение, колесо — скорость
        public bool flyMode;
        // ручное управление Су-25 забирает WASD/QE у камеры (стрелки продолжают двигать камеру)
        public static bool SuppressMoveKeys;
        Vector3 flyPos;
        float flyYawDeg, flyPitchDeg;
        float flySpeed = 70f;
        Vector3 flyVel;
        public float FlySpeed { get { return flySpeed; } }

        public void EnterFly()
        {
            if (flyMode || cam == null) return;
            chaseActive = false;
            flyMode = true;
            flyPos = cam.transform.position;
            flyYawDeg = yaw * Mathf.Rad2Deg + 180f;
            flyPitchDeg = Mathf.Clamp(-pitch * Mathf.Rad2Deg, -82f, 82f);
            flySpeed = 70f;
            flyVel = Vector3.zero;
            shake = 0f;
        }

        public void ExitFly()
        {
            if (!flyMode) return;
            flyMode = false;
            float yr = flyYawDeg * Mathf.Deg2Rad;
            float p = Mathf.Clamp(-flyPitchDeg * Mathf.Deg2Rad, MinPitch, MaxPitch);
            float fy = 0.45f + FM.Smoothstep(64f, 12f, MinDistance) * 1.85f;
            float d = Mathf.Clamp((flyPos.y - fy) / Mathf.Sin(p), MinDistance, MaxDistance);
            fy = 0.45f + FM.Smoothstep(64f, 12f, d) * 1.85f;
            d = Mathf.Clamp((flyPos.y - fy) / Mathf.Sin(p), MinDistance, MaxDistance);
            fy = 0.45f + FM.Smoothstep(64f, 12f, d) * 1.85f;
            float yawN = yr - Mathf.PI;
            float hc = Mathf.Cos(p) * d;
            float tx = Mathf.Clamp(flyPos.x - Mathf.Sin(yawN) * hc, FConfig.FocusMinX, FConfig.FocusMaxX);
            float tz = Mathf.Clamp(flyPos.z - Mathf.Cos(yawN) * hc, FConfig.FocusMinZ, FConfig.FocusMaxZ);
            desiredYaw = yawN; desiredPitch = p; desiredDistance = d; desiredTarget = new Vector2(tx, tz);
            yaw = desiredYaw; pitch = desiredPitch; distance = desiredDistance; target = desiredTarget; focusY = fy;
            panVelocity = Vector2.zero;
            shake = 0f;
        }

        public void DebugFlySet(Vector3 pos, float yawDeg, float pitchDeg)
        {
            flyPos = pos;
            flyYawDeg = yawDeg;
            flyPitchDeg = Mathf.Clamp(pitchDeg, -82f, 82f);
            flyVel = Vector3.zero;
        }

        void UpdateFly(float sdt)
        {
            var mouse = Mouse.current;
            if (mouse != null)
            {
                Vector2 d = mouse.delta.ReadValue();
                flyYawDeg += d.x * 0.13f * FSettings.MouseSens;
                flyPitchDeg = Mathf.Clamp(flyPitchDeg + d.y * 0.13f * FSettings.MouseSens, -82f, 82f);
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f) flySpeed = Mathf.Clamp(flySpeed * Mathf.Exp(scroll * 0.0008f), 8f, 420f);
            }
            float ix = 0f, iz = 0f, iy = 0f;
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) iz += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) iz -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) ix += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) ix -= 1f;
                if (kb.eKey.isPressed) iy += 1f;
                if (kb.qKey.isPressed) iy -= 1f;
            }
            float yr = flyYawDeg * Mathf.Deg2Rad, pr = flyPitchDeg * Mathf.Deg2Rad;
            Vector3 fwd = new Vector3(Mathf.Sin(yr) * Mathf.Cos(pr), Mathf.Sin(pr), Mathf.Cos(yr) * Mathf.Cos(pr));
            Vector3 right = new Vector3(Mathf.Cos(yr), 0f, -Mathf.Sin(yr));
            Vector3 wish = fwd * iz + right * ix + Vector3.up * iy;
            if (wish.sqrMagnitude > 1f) wish.Normalize();
            float speed = flySpeed * ((kb != null && (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed)) ? 3.2f : 1f);
            flyVel = Vector3.Lerp(flyVel, wish * speed, 1f - Mathf.Exp(-7f * sdt));
            flyPos += flyVel * sdt;
            flyPos.x = Mathf.Clamp(flyPos.x, FConfig.MapMinX + 1f, FConfig.MapMaxX - 1f);
            flyPos.z = Mathf.Clamp(flyPos.z, FConfig.MapMinZ + 1f, FConfig.MapMaxZ - 1f);
            flyPos.y = Mathf.Clamp(flyPos.y, FConfig.TerrainY(flyPos.x, flyPos.z) + 0.8f, 480f);
            cam.transform.position = flyPos;
            cam.transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);
            if (cam.fieldOfView != 52f) cam.fieldOfView = 52f;
        }

        public void BeginChase(Vector3 pos, Vector3 fwd)
        {
            chasePos = pos;
            chaseFwd = fwd;
            chaseActive = true;
            chaseInit = false;
        }

        public void SetChaseTarget(Vector3 pos, Vector3 fwd)
        {
            chasePos = pos;
            chaseFwd = fwd;
            chaseActive = true;
        }

        public void EndChase()
        {
            chaseActive = false;
        }

        public void ChaseZoom(float deltaY)
        {
            float delta = Mathf.Clamp(deltaY, -240f, 240f);
            chaseDist = Mathf.Clamp(chaseDist * Mathf.Exp(delta * 0.002f), 5f, 18f);
        }

        public void ResetChase()
        {
            chaseActive = false;
            chaseBlend = 0f;
            chaseInit = false;
            chaseDist = 8.4f;
            chaseViewZoom = 0;
            if (cam != null) cam.fieldOfView = 38f;
        }

        // оптический канал: 1× / 1.65× / 2.5× (сужение FOV камеры сопровождения)
        static readonly float[] chaseZoomFov = { 1f, 0.6f, 0.4f };
        public int chaseViewZoom;
        public float ChaseFovScale { get { return chaseZoomFov[Mathf.Clamp(chaseViewZoom, 0, chaseZoomFov.Length - 1)]; } }
        public void CycleChaseZoom()
        {
            chaseViewZoom = (chaseViewZoom + 1) % chaseZoomFov.Length;
        }

        void UpdateChase(float sdt)
        {
            chaseBlend = Mathf.MoveTowards(chaseBlend, chaseActive ? 1f : 0f, sdt * (chaseActive ? 2.6f : 2.2f));
            if (chaseBlend <= 0.0001f)
            {
                if (cam.fieldOfView != 38f) cam.fieldOfView = 38f;
                return;
            }
            Vector3 f = chaseFwd;
            f.y = 0f;
            if (f.sqrMagnitude < 1e-4f) f = Vector3.forward; else f.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, f);
            float d = chaseDist;
            Vector3 desiredPos = chasePos - f * (0.62f * d) + right * (0.78f * d) + Vector3.up * (0.36f * d + 0.5f);
            if (desiredPos.y < FConfig.GroundY + 1.3f) desiredPos.y = FConfig.GroundY + 1.3f;
            Vector3 desiredLook = chasePos + f * 3.5f + Vector3.up * 0.4f;
            if (!chaseInit)
            {
                chaseInit = true;
                chaseCamPos = cam.transform.position;
                chaseLookPos = cam.transform.position + cam.transform.forward * Mathf.Max(4f, Vector3.Distance(cam.transform.position, desiredLook));
            }
            chaseCamPos = Vector3.Lerp(chaseCamPos, desiredPos, 1f - Mathf.Exp(-8.5f * sdt));
            chaseLookPos = Vector3.Lerp(chaseLookPos, desiredLook, 1f - Mathf.Exp(-11f * sdt));
            Vector3 dir = chaseLookPos - chaseCamPos;
            if (dir.sqrMagnitude < 1e-4f) dir = Vector3.forward;
            Quaternion chaseRot = Quaternion.LookRotation(dir, Vector3.up);
            float b = chaseBlend * chaseBlend * (3f - 2f * chaseBlend);
            cam.transform.position = Vector3.Lerp(cam.transform.position, chaseCamPos, b);
            cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, chaseRot, b);
            cam.fieldOfView = Mathf.Lerp(38f, 46f * ChaseFovScale, b);
        }

        // Камера ручного пилотирования Су-25: вид за хвостом, жёстко привязанный к ориентации самолёта.
        // Поза считается напрямую из положения и кватерниона каждый кадр (без инерционного следования),
        // вынос и FOV растут со скоростью, переход туда/обратно — сверхбыстрый (≈0.06–0.12 с).
        public bool su25View = true;
        public bool su25Active;
        public float Su25Blend { get { return su25Blend; } }
        public bool Su25ChaseOn { get { return su25Active && su25View && su25Blend > 0.5f; } }
        Vector3 su25Pos;
        Quaternion su25Att = Quaternion.identity;
        float su25Speed, su25Blend;

        public void SetSu25State(bool active, Vector3 pos, Quaternion att, float speed)
        {
            su25Active = active;
            if (!active || speed < 1f) return;
            su25Pos = pos; su25Att = att; su25Speed = speed;
        }

        public bool ToggleSu25View()
        {
            su25View = !su25View;
            return su25View;
        }

        void UpdateSu25Chase(float sdt)
        {
            if (chaseActive) { su25Blend = 0f; return; }
            bool want = su25View && su25Active;
            su25Blend = Mathf.MoveTowards(su25Blend, want ? 1f : 0f, sdt * (want ? 16f : 9f));
            if (su25Blend <= 0.0001f) return;
            Vector3 fwd = su25Att * Vector3.forward;
            Vector3 up = su25Att * Vector3.up;
            // динамический вынос и угол обзора от скорости: на разгоне камера отходит дальше и смотрит шире
            float vk = Mathf.Clamp01((su25Speed - 55f) / 110f);
            float dist = Mathf.Lerp(18f, 34f, vk);
            float fov = Mathf.Lerp(50f, 70f, vk);
            Vector3 desiredPos = su25Pos - fwd * dist + up * (dist * 0.32f);
            float minY = FConfig.TerrainY(desiredPos.x, desiredPos.z) + 1.5f;
            if (desiredPos.y < minY) desiredPos.y = minY;
            Vector3 lookAt = su25Pos + fwd * (dist * 1.6f) + up * 1.2f;
            Vector3 dir = lookAt - desiredPos;
            Vector3 camUp = Vector3.Slerp(Vector3.up, up, 0.5f);
            if (dir.sqrMagnitude < 1e-4f) dir = fwd;
            Quaternion desiredRot = Quaternion.LookRotation(dir, camUp);
            float b = su25Blend * su25Blend * (3f - 2f * su25Blend);
            if (b >= 0.9995f)
            {
                cam.transform.position = desiredPos;
                cam.transform.rotation = desiredRot;
                cam.fieldOfView = fov;
            }
            else
            {
                cam.transform.position = Vector3.Lerp(cam.transform.position, desiredPos, b);
                cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, desiredRot, b);
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, fov, b);
            }
        }

        public void Init(Camera camera)
        {
            cam = camera;
            cam.fieldOfView = 38f;
            cam.nearClipPlane = 0.25f;
            cam.farClipPlane = 14000f;
            yaw = desiredYaw = DefaultYaw;
            pitch = desiredPitch = DefaultPitch;
            distance = desiredDistance = DefaultDistance;
            target = desiredTarget = DefaultTarget;
            panVelocity = Vector2.zero;
            focusY = 0.45f;
            shake = 0f;
            Update(0.016f);
        }

        public void ResetView()
        {
            desiredYaw = DefaultYaw;
            desiredPitch = DefaultPitch;
            desiredDistance = DefaultDistance;
            desiredTarget = DefaultTarget;
            panVelocity = Vector2.zero;
        }

        public void FocusOn(float x, float z, float? distanceOverride = null)
        {
            desiredTarget.x = Mathf.Clamp(x, FConfig.FocusMinX, FConfig.FocusMaxX);
            desiredTarget.y = Mathf.Clamp(z, FConfig.FocusMinZ, FConfig.FocusMaxZ);
            if (distanceOverride.HasValue)
            {
                desiredDistance = Mathf.Clamp(distanceOverride.Value, MinDistance, MaxDistance);
            }
        }

        public float AddShake(float amount, float worldX, float worldZ)
        {
            float dx = worldX - target.x, dz = worldZ - target.y;
            float dist = Mathf.Sqrt(dx * dx + dz * dz);
            float focusFactor = 0.34f + 0.66f * Mathf.Clamp01(1f - dist / 56f);
            shake = Mathf.Min(1.9f, shake + amount * focusFactor * FSettings.ShakeScale);
            return focusFactor;
        }

        // dx/dy in browser-like conventions: dx positive to the right, dy positive when the pointer moves down
        public void DragDelta(float dx, float dy)
        {
            desiredYaw += dx * 0.0052f * FSettings.MouseSens;
            desiredPitch = Mathf.Clamp(desiredPitch + dy * 0.0042f * FSettings.MouseSens, MinPitch, MaxPitch);
        }

        // deltaY in wheel-event convention: positive zooms out, negative zooms in
        public void Wheel(float deltaY)
        {
            float delta = Mathf.Clamp(deltaY, -240f, 240f);
            desiredDistance = Mathf.Clamp(desiredDistance * Mathf.Exp(delta * 0.0017f), MinDistance, MaxDistance);
        }

        public void Update(float dt)
        {
            time += dt;
            float sdt = Mathf.Min(dt, 0.05f);

            if (flyMode && !chaseActive)
            {
                UpdateFly(sdt);
                return;
            }

            float ix = 0f, iz = 0f;
            var kb = Keyboard.current;
            if (kb != null)
            {
                bool mod = kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed || kb.leftAltKey.isPressed || kb.rightAltKey.isPressed || kb.leftMetaKey.isPressed || kb.rightMetaKey.isPressed;
                if (!mod)
                {
                    bool mv = !SuppressMoveKeys;
                    if ((mv && kb.wKey.isPressed) || kb.upArrowKey.isPressed) iz += 1f;
                    if ((mv && kb.sKey.isPressed) || kb.downArrowKey.isPressed) iz -= 1f;
                    if ((mv && kb.dKey.isPressed) || kb.rightArrowKey.isPressed) ix += 1f;
                    if ((mv && kb.aKey.isPressed) || kb.leftArrowKey.isPressed) ix -= 1f;
                }
            }
            if (ix != 0f || iz != 0f)
            {
                float len = Mathf.Sqrt(ix * ix + iz * iz);
                ix /= len;
                iz /= len;
            }
            float fwdX = -Mathf.Sin(yaw);
            float fwdZ = -Mathf.Cos(yaw);
            // world-space right is mirrored versus the web build because the Unity view is mirrored
            float rightX = -Mathf.Cos(yaw);
            float rightZ = Mathf.Sin(yaw);
            float speed = Mathf.Clamp(distance * 0.5f, 8f, 130f);
            float desVX = (fwdX * iz + rightX * ix) * speed;
            float desVZ = (fwdZ * iz + rightZ * ix) * speed;
            float panLambda = 1f - Mathf.Exp(-9f * sdt);
            panVelocity.x += (desVX - panVelocity.x) * panLambda;
            panVelocity.y += (desVZ - panVelocity.y) * panLambda;
            desiredTarget.x = Mathf.Clamp(desiredTarget.x + panVelocity.x * sdt, FConfig.FocusMinX, FConfig.FocusMaxX);
            desiredTarget.y = Mathf.Clamp(desiredTarget.y + panVelocity.y * sdt, FConfig.FocusMinZ, FConfig.FocusMaxZ);

            float lambda = 1f - Mathf.Exp(-11f * sdt);
            yaw = Mathf.Lerp(yaw, desiredYaw, lambda);
            pitch = Mathf.Lerp(pitch, desiredPitch, lambda);
            distance = Mathf.Lerp(distance, desiredDistance, 1f - Mathf.Exp(-17f * sdt));
            target.x = Mathf.Lerp(target.x, desiredTarget.x, lambda);
            target.y = Mathf.Lerp(target.y, desiredTarget.y, lambda);

            float closeFactor = FM.Smoothstep(64f, 12f, distance);
            float desiredFocusY = 0.45f + closeFactor * 1.85f;
            focusY = Mathf.Lerp(focusY, desiredFocusY, 1f - Mathf.Exp(-7f * sdt));

            Vector3 ct = new Vector3(target.x, focusY, target.y);
            float cp = Mathf.Cos(pitch) * distance;
            float sy = Mathf.Sin(pitch) * distance;
            Vector3 camPos = new Vector3(ct.x + Mathf.Sin(yaw) * cp, ct.y + sy, ct.z + Mathf.Cos(yaw) * cp);
            cam.transform.position = camPos;
            cam.transform.rotation = Quaternion.LookRotation(ct - camPos, Vector3.up);

            UpdateChase(sdt);
            UpdateSu25Chase(sdt);

            shake = Mathf.Max(0f, shake - (1.9f + shake * 2.4f) * sdt);
            if (shake > 0.001f)
            {
                float t = time;
                float amp = shake * (0.24f + distance * 0.0062f);
                float ox = (Mathf.Sin(t * 47.3f) * 0.6f + Mathf.Sin(t * 71.7f + 1.2f) * 0.4f) * amp;
                float oy = (Mathf.Sin(t * 53.1f + 2.4f) * 0.6f + Mathf.Sin(t * 83.3f + 0.6f) * 0.4f) * amp;
                float roll = Mathf.Sin(t * 39.7f + 0.8f) * shake * 0.011f;
                var tr = cam.transform;
                tr.position += tr.right * ox + tr.up * oy;
                tr.rotation = tr.rotation * Quaternion.Euler(0f, 0f, roll * Mathf.Rad2Deg);
            }
        }

        // screenX/screenY are Unity screen pixels (origin bottom-left)
        public bool ScreenToGround(float screenX, float screenY, float planeY, out Vector3 hit)
        {
            hit = Vector3.zero;
            Ray ray = cam.ScreenPointToRay(new Vector3(screenX, screenY, 0f));
            if (Mathf.Abs(ray.direction.y) < 1e-5f) return false;
            float t = (planeY - ray.origin.y) / ray.direction.y;
            if (t < 0f) return false;
            hit = ray.origin + ray.direction * t;
            return true;
        }
    }
}
