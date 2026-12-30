using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace SharedLib.Utils
{
    /// <summary>
    /// 乐谱播放工具
    /// </summary>
    public class SheetPlayUtil
    {
        /// <summary>
        /// v2 播放器进程；v1 由 SheetPlayer 自行管理单实例
        /// key=乐谱ID, value=线程
        /// </summary>
        private static readonly Dictionary<int, Process> _PlayerProcessDictionary = new Dictionary<int, Process>();

        /// <summary>
        /// 根据乐谱id打开播放器
        /// </summary>
        /// <param name="ypid">乐谱ID</param>
        /// <param name="version">1 使用 SheetPlayer, 2 使用v2版exe播放器</param>
        /// <param name="isHide">true 隐藏播放器窗口</param>
        /// <param name="playerDirectory">SheetPlayer.exe 所在目录，仅 v1 使用</param>
        /// <param name="gateway">乐谱服务地址，原样传给 SheetPlayer</param>
        public static void ExePlayById(int ypid, int version, bool isHide, string? playerDirectory = null, string? gateway = null)
        {
            var process = StartPlayer(ypid, version, isHide, playerDirectory, gateway);
            if (version == 1) process.Dispose();
        }

        // The caller owns v1 handles. The process dictionary retains v2 handles for Exit.
        public static Process StartPlayer(int ypid, int version, bool isHide, string? playerDirectory = null, string? gateway = null)
        {
            var startInfo = CreatePlayerStartInfo(ypid, version, isHide, playerDirectory, gateway);
            var process = Process.Start(startInfo) ?? throw new InvalidOperationException("无法启动播放器");
            if (version == 2) _PlayerProcessDictionary.Add(ypid, process);
            return process;
        }

        public static ProcessStartInfo CreatePlayerStartInfo(int ypid, int version, bool isHide, string? playerDirectory = null, string? gateway = null)
        {
            if (version == 1)
            {
                if (string.IsNullOrWhiteSpace(playerDirectory))
                {
                    throw new InvalidOperationException("请先在设置中配置 SheetPlayer 播放器目录");
                }
                var directory = Path.GetFullPath(playerDirectory);
                var executable = Path.Combine(directory, "SheetPlayer.exe");
                if (!File.Exists(executable))
                {
                    throw new FileNotFoundException("配置的播放器目录中未找到 SheetPlayer.exe，请在设置中选择发布目录", executable);
                }
                var startInfo = new ProcessStartInfo
                {
                    FileName = executable,
                    WorkingDirectory = directory,
                    UseShellExecute = false,
                    WindowStyle = isHide ? ProcessWindowStyle.Hidden : ProcessWindowStyle.Normal
                };
                startInfo.ArgumentList.Add("--ypid");
                startInfo.ArgumentList.Add(ypid.ToString(System.Globalization.CultureInfo.InvariantCulture));
                startInfo.ArgumentList.Add("--gateway=" + gateway);
                return startInfo;
            }
            else if (version == 2)
            {
                return new ProcessStartInfo()
                {
                    FileName = Path.Combine(Environment.CurrentDirectory, "Assets", "exe", "77player.exe"),
                    WindowStyle = isHide ? ProcessWindowStyle.Hidden : ProcessWindowStyle.Normal,//关键代码
                    Arguments = string.Format("file=http://www.fucktan8.com/open_yp.php?ypid={0}&uid=999999999", ypid)
                };
            }
            else
            {
                throw new Exception("不支持的播放器版本");
            }
        }

        /// <summary>
        /// 退出 v2 播放器进程, 并删除管理key
        /// 此处有个问题, 如果直接关闭播放器, 此处不会有通知, 考虑到占用不会太高, 暂时不处理
        /// </summary>
        public static void Exit(int ypid)
        {
            var hasKey = ExitProcess(ypid);
            if (hasKey) _PlayerProcessDictionary.Remove(ypid);
        }

        /// <summary>
        /// 退出线程
        /// </summary>
        /// <param name="ypid"></param>
        /// <returns></returns>
        private static bool ExitProcess(int ypid)
        {
            if (!_PlayerProcessDictionary.ContainsKey(ypid))
            {
                return false;
            }
            var playerProcess = _PlayerProcessDictionary[ypid];
            //检查进程是否存在
            if (null != playerProcess && !playerProcess.HasExited)
            {
                playerProcess.CloseMainWindow();
                if (!playerProcess.HasExited)
                {
                    playerProcess.Kill();
                }
            }
            return true;
        }

        /// <summary>
        /// 退出全部
        /// </summary>
        public static void ExitAll()
        {
            foreach (var k in _PlayerProcessDictionary)
            {
                ExitProcess(k.Key);
            }
        }

        /// <summary>
        /// 重新请求播放；v1 的重复请求由 SheetPlayer 处理
        /// </summary>
        /// <param name="prevYpid">重启前的乐谱ID</param>
        /// <param name="ypid">新的乐谱ID</param>
        /// <param name="ver"></param>
        /// <param name="isHide"></param>
        public static void Restart(int? ypid, int ver, bool isHide, string? playerDirectory = null, string? gateway = null)
        {
            if (ver != 1) Exit(ypid.GetValueOrDefault());
            ExePlayById(ypid.GetValueOrDefault(), ver, isHide, playerDirectory, gateway);
        }

        /// <summary>
        /// 判断播放器是否为隐藏启动
        /// </summary>
        /// <param name="ypid"></param>
        /// <returns></returns>
        public static bool? IsHideStarted(int ypid)
        {
            if (!_PlayerProcessDictionary.ContainsKey(ypid))
            {
                return false;
            }
            return _PlayerProcessDictionary[ypid].StartInfo.WindowStyle == ProcessWindowStyle.Hidden;
        }




        // The shared secret salt embedded byte-by-byte in getURL (ebp-288..ebp-272).
        const string Secret = "flabh_yt-2014_s_s";

        const string UrlFormat =
            "http://www.77music.com/flash_get_yp_info.php?ypid={0}&sccode={1}&r1={2}&r2={3}&input=123";

        // ---- Park-Miller minimal-standard LCG (multiplier 16807, modulus 2^31-1),
        // ---- implemented with Schrage's trick, exactly as in the decompiled code.
        // ---- Returns the new random value (already normalized to [0, 2^31-1))
        // ---- and updates `seed` to it.
        private static int NextRand(ref int seed)
        {
            const int Q = 127773;
            const int R = 2836;       // = 16807 - (16807/127773)*127773 ... used in Schrage
            const int A = 16807;

            int hi = seed / Q;
            int rem = seed - hi * Q;            // seed mod Q
            int t = hi * R;
            int val = rem * A - t;              // Schrage result, may be negative
            val = (val >= 0) ? val : val + 2147483647;
            if (val == 0) val = 123459876;      // mirror the C code's zero guard
            seed = val;
            return val;
        }

        // Generate the per-call nonce (r1, r2) from a seed, the way getURL does.
        private static void GenerateNonce(int seed, out int r1, out int r2)
        {
            if (seed == 0) seed = 123459876;    // getSecsSetMS()==0 fallback
            int first = NextRand(ref seed);     // -> r1
            int second = NextRand(ref seed);    // -> r2
            r1 = (first & 0x7FFFFFFF) % 10000;
            r2 = (second & 0x7FFFFFFF) % 10000;
        }

        // sccode = lowercase hex of MD5( sprintf("%d%d%s%d", r2, ypid, Secret, r1) )
        public static string ComputeSccode(int ypid, int r1, int r2)
        {
            string preimage = $"{r2}{ypid}{Secret}{r1}";
            using (var md5 = MD5.Create())
            {
                byte[] digest = md5.ComputeHash(Encoding.UTF8.GetBytes(preimage));
                var sb = new StringBuilder(digest.Length * 2);
                foreach (byte b in digest)
                    sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        private static string BuildUrl(int ypid, int r1, int r2, string sccode)
        {
            return string.Format(UrlFormat, ypid, sccode, r1, r2);
        }

        //public static void Main(string[] args)
        //{
        //    if (args.Length == 0)
        //    {
        //        return SelfTest() ? 0 : 1;
        //    }

        //    if (args.Length == 3 &&
        //        int.TryParse(args[0], out int y) &&
        //        int.TryParse(args[1], out int a) &&
        //        int.TryParse(args[2], out int b))
        //    {
        //        int ypid = y, r1 = a, r2 = b;
        //        string sccode = ComputeSccode(ypid, r1, r2);
        //        Console.WriteLine("ypid   = " + ypid);
        //        Console.WriteLine("r1,r2  = " + r1 + "," + r2);
        //        Console.WriteLine("sccode = " + sccode);
        //        Console.WriteLine("url    = " + BuildUrl(ypid, r1, r2, sccode));
        //        return 0;
        //    }

        //    if (args.Length == 3 && args[2] == "-rand" &&
        //        int.TryParse(args[0], out int yp) &&
        //        int.TryParse(args[1], out int sd))
        //    {
        //        GenerateNonce(sd, out int r1, out int r2);
        //        string sccode = ComputeSccode(yp, r1, r2);
        //        Console.WriteLine("seed   = " + sd);
        //        Console.WriteLine("ypid   = " + yp);
        //        Console.WriteLine("r1,r2  = " + r1 + "," + r2 + "  (from LCG)");
        //        Console.WriteLine("sccode = " + sccode);
        //        Console.WriteLine("url    = " + BuildUrl(yp, r1, r2, sccode));
        //        return 0;
        //    }

        //    Console.WriteLine("Usage:");
        //    Console.WriteLine("  geturl_verify                -> self-test");
        //    Console.WriteLine("  geturl_verify <ypid> <r1> <r2>");
        //    Console.WriteLine("  geturl_verify <ypid> <seed> -rand");
        //    return 1;
        //}








    }
}
