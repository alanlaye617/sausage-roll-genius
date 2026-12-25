using System;
using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;

namespace RollInput
{
    public static class ScreenshotProtocol
    {
        public static string NormalizeFormat(string raw)
        {
            string s = (raw ?? "").Trim().ToLowerInvariant();
            if (s.Length == 0 || s == "png") return "png";
            if (s == "jpg" || s == "jpeg") return "jpg";
            return null;
        }

        public static string FormatOk(string format, int width, int height)
        {
            return "ok " + format + " " + width + "x" + height;
        }

        public static string FormatError(string reason)
        {
            string msg = (reason ?? "unknown").Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (msg.Length == 0) msg = "unknown";
            return "error " + msg;
        }
    }

    internal sealed class ScreenshotRunner : MonoBehaviour
    {
        static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        static ScreenshotRunner instance;

        public static bool IsBusy { get; private set; }

        public static bool StartCapture(string root, string id, string format)
        {
            if (IsBusy) return false;
            try
            {
                if (instance == null)
                {
                    GameObject go = new GameObject("RollInputScreenshotRunner");
                    go.hideFlags = HideFlags.HideAndDontSave;
                    DontDestroyOnLoad(go);
                    instance = go.AddComponent<ScreenshotRunner>();
                }
                IsBusy = true;
                instance.StartCoroutine(instance.CaptureCoroutine(root, id, format));
                return true;
            }
            catch (Exception e)
            {
                IsBusy = false;
                WriteStatus(root, id, ScreenshotProtocol.FormatError(e.Message));
                return false;
            }
        }

        public static void WriteStatus(string root, string id, string line)
        {
            try
            {
                string dst = Path.Combine(root, id + ".shot");
                string tmp = dst + ".pending";
                File.WriteAllText(tmp, line, Utf8NoBom);
                File.Move(tmp, dst);
            }
            catch (Exception e)
            {
                Debug.LogError("RollInput screenshot status error: " + e.Message);
            }
        }

        IEnumerator CaptureCoroutine(string root, string id, string format)
        {
            yield return new WaitForEndOfFrame();
            Texture2D tex = null;
            try
            {
                if (Screen.width <= 0 || Screen.height <= 0)
                {
                    WriteStatus(root, id, ScreenshotProtocol.FormatError("screen unavailable (window may be minimized)"));
                    yield break;
                }

                tex = ScreenCapture.CaptureScreenshotAsTexture();
                if (tex == null || tex.width <= 0 || tex.height <= 0)
                {
                    WriteStatus(root, id, ScreenshotProtocol.FormatError("empty frame captured (window may be minimized)"));
                    yield break;
                }

                byte[] bytes = format == "jpg"
                    ? ImageConversion.EncodeToJPG(tex, 90)
                    : ImageConversion.EncodeToPNG(tex);
                if (bytes == null || bytes.Length == 0)
                {
                    WriteStatus(root, id, ScreenshotProtocol.FormatError("image encoding returned empty bytes"));
                    yield break;
                }

                string imgDst = Path.Combine(root, id + ".shot.img");
                string imgTmp = imgDst + ".pending";
                File.WriteAllBytes(imgTmp, bytes);
                File.Move(imgTmp, imgDst);

                WriteStatus(root, id, ScreenshotProtocol.FormatOk(format, tex.width, tex.height));
            }
            catch (Exception e)
            {
                WriteStatus(root, id, ScreenshotProtocol.FormatError(e.Message));
            }
            finally
            {
                if (tex != null) Destroy(tex);
                IsBusy = false;
            }
        }
    }
}
