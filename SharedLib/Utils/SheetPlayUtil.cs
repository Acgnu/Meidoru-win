using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace SharedLib.Utils
{
    /// <summary>
    /// flash 播放工具
    /// </summary>
    public class SheetPlayUtil
    {
        /// <summary>
        /// FlashPlayer.exe 执行时信任的swf配置目录
        /// 修改过的flash请求localhost执行会受到flashplayer的安全限制
        /// 此处创建白名单文件解除限制
        /// </summary>
        private static readonly string mFlashSecurityPath = Path.Combine("Macromedia", "Flash Player", "#Security", "FlashPlayerTrust");
        /// <summary>
        /// 针对此应用程序的配置文件
        /// </summary>
        private static readonly string mFlashTrustFileName = "acgnux_flash.cfg";
        /// <summary>
        /// flash exe线程
        /// key=乐谱ID, value=线程
        /// </summary>
        private static readonly Dictionary<int, Process> _PlayerProcessDictionary = new Dictionary<int, Process>();
        /// <summary>
        /// 标记信任文件是否已经检查
        /// </summary>
        private static bool _CheckedTrustFile = false;

        /// <summary>
        /// 使用外部flashplayer.exe播放swf文件
        /// </summary>
        /// <param name="command">
        /// <param name="isHide">true 最小化启动</param>
        /// 命令行
        /// </param>
        //public static void ExePlay(string command, bool isHide)
        //{
        //Exit();
        //mFlashProcess = new Process();
        //mFlashProcess.StartInfo.FileName = Environment.CurrentDirectory + @"\Assets\flash\flashplayer.exe";
        //mFlashProcess.StartInfo.WorkingDirectory = Environment.CurrentDirectory + "/maininteractive/ccv/";//程序闪退问题，要强行指定工作目录
        //mFlashProcess.StartInfo.UseShellExecute = true;//关键代码
        //mFlashProcess.StartInfo.WindowStyle = isHide ? ProcessWindowStyle.isHide : ProcessWindowStyle.Normal;//关键代码
        //mFlashProcess.StartInfo.Arguments = command;
        //mFlashProcess.Start();
        //mFlashProcess = Process.Start(Environment.CurrentDirectory + @"\Assets\flash\flashplayer.exe", command);
        //}

        /// <summary>
        /// 根据乐谱id打开播放器
        /// </summary>
        /// <param name="ypid">乐谱ID</param>
        /// <param name="version">1 使用 flash播放器, 2 使用v2版exe播放器</param>
        /// <param name="isHide">true 隐藏播放器窗口</param>
        public static void ExePlayById(int ypid, int version, bool isHide)
        {
            Process? playerProcess;
            if (version == 1)
            {
                //检查信任文件是否存在
                WriteTrustFile();

                playerProcess = Process.Start(new ProcessStartInfo()
                {
                    FileName = Path.Combine(Environment.CurrentDirectory, "Assets", "flash", "flashplayer.exe"),
                    WindowStyle = isHide ? ProcessWindowStyle.Hidden : ProcessWindowStyle.Normal,//关键代码
                    Arguments = Path.Combine(Environment.CurrentDirectory, "Assets", "flash", "sheet-player", "Main.swf?id=" + ypid),
                });
            }
            else if (version == 2)
            {
                playerProcess = Process.Start(new ProcessStartInfo()
                {
                    FileName = Path.Combine(Environment.CurrentDirectory, "Assets", "exe", "77player.exe"),
                    WindowStyle = isHide ? ProcessWindowStyle.Hidden : ProcessWindowStyle.Normal,//关键代码
                    Arguments = string.Format("file=http://www.fucktan8.com/open_yp.php?ypid={0}&uid=999999999", ypid)
                });
            }
            else
            {
                throw new Exception("不支持的播放器版本");
            }
            _PlayerProcessDictionary.Add(ypid, playerProcess);
        }

        /// <summary>
        /// 退出flash线程, 并删除管理key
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
                //mFlashProcess.Close();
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
        /// 重启Flash播放器
        /// </summary>
        /// <param name="prevYpid">重启前的乐谱ID</param>
        /// <param name="ypid">新的乐谱ID</param>
        /// <param name="ver"></param>
        /// <param name="isHide"></param>
        public static void Restart(int? ypid, int ver, bool isHide)
        {
            Exit(ypid.GetValueOrDefault());
            ExePlayById(ypid.GetValueOrDefault(), ver, isHide);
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

        /// <summary>
        /// 检查信任文件存在, 不存在则创建
        /// </summary>
        public static void WriteTrustFile()
        {
            if (_CheckedTrustFile)
            {
                return;
            }
            //检查信任文件是否存在
            var appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var trustFolderPath = Path.Combine(appDataPath, mFlashSecurityPath);
            var trustFilePath = Path.Combine(trustFolderPath, mFlashTrustFileName);
            var trustContent = Path.Combine(Environment.CurrentDirectory, "Assets", "flash");
            if (File.Exists(trustFilePath))
            {
                var content = File.ReadAllText(trustFilePath);
                if (string.Equals(trustContent, content))
                {
                    _CheckedTrustFile = true;
                    return;
                }
            }
            FileUtil.SaveStringToFile(trustContent, trustFolderPath, mFlashTrustFileName);
            _CheckedTrustFile = true;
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