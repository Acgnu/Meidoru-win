using AcgnuX.Source.Model;
using AcgnuX.Source.Utils;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace AcgnuX.Controls
{
    /// <summary>
    /// 异步图片控件
    /// </summary>
    public class AsyncImage : Image
    {
        /// <summary>
        /// 磁盘缓存目录(用户临时目录下的子目录)
        /// </summary>
        private static readonly string CacheDirectory =
            Path.Combine(Path.GetTempPath(), "Meidoru", "CoverCache");

        /// <summary>
        /// 用于下载图片的HttpClient(静态复用, 不做内存缓存)
        /// </summary>
        private static readonly HttpClient HttpClient = new HttpClient();

        /// <summary>
        /// 图片URL属性(从URL下载并按URL哈希缓存到用户临时目录)
        /// </summary>
        public static readonly DependencyProperty ImageUrlProperty =
            DependencyProperty.Register(
                nameof(ImageUrl),
                typeof(string),
                typeof(AsyncImage),
                new PropertyMetadata(async (o, e) =>
                    await ((AsyncImage)o).LoadImageUrlAsync((string)e.NewValue)));

        /// <summary>
        /// 图片路径属性
        /// </summary>
        public static readonly DependencyProperty ImagePathProperty =
            DependencyProperty.Register(
                nameof(ImagePath),
                typeof(string),
                typeof(AsyncImage),
                new PropertyMetadata(async (o, e) =>
                    await ((AsyncImage)o).LoadImageAsync((string)e.NewValue)));

        /// <summary>
        /// 图片字节属性
        /// </summary>
        public static readonly DependencyProperty ImageBytesProperty =
            DependencyProperty.Register(
                nameof(ImageBytes),
                typeof(ByteArray),
                typeof(AsyncImage),
                new PropertyMetadata(async (o, e) =>
                    await ((AsyncImage)o).LoadImageBytesAsync((ByteArray)e.NewValue)));

        /// <summary>
        /// 图片加载失败属性(URL为空或下载/解码失败时为true, 供外部回退默认封面)
        /// </summary>
        public static readonly DependencyProperty IsFailedProperty =
            DependencyProperty.Register(
                nameof(IsFailed),
                typeof(bool),
                typeof(AsyncImage),
                new PropertyMetadata(false));


        /// <summary>
        /// 图片URL, 从URL下载并按URL哈希缓存到用户临时目录
        /// </summary>
        public string ImageUrl
        {
            get { return (string)GetValue(ImageUrlProperty); }
            set { SetValue(ImageUrlProperty, value); }
        }

        /// <summary>
        /// 图片加载失败状态(URL为空或下载/解码失败为true)
        /// </summary>
        public bool IsFailed
        {
            get { return (bool)GetValue(IsFailedProperty); }
            set { SetValue(IsFailedProperty, value); }
        }

        /// <summary>
        /// 图片路径, 适用于以文件路径创建
        /// </summary>
        public string ImagePath
        {
            get { return (string)GetValue(ImagePathProperty); }
            set { SetValue(ImagePathProperty, value); }
        }

        /// <summary>
        /// 图片字节, 适用于以文件字节创建
        /// </summary>
        public ByteArray ImageBytes
        {
            get { return (ByteArray)GetValue(ImageBytesProperty); }
            set { SetValue(ImageBytesProperty, value); }
        }

        /// <summary>
        /// 异步读取文件路径
        /// </summary>
        /// <param name="imagePath"></param>
        /// <returns></returns>
        private async Task LoadImageAsync(string imagePath)
        {
            Source = await Task.Run(() =>
            {
                if (!File.Exists(imagePath)) return null;

                try
                {
                    return ImageUtil.GetBitmapImage(imagePath);
                }
                catch (Exception exp)
                {
                    Console.WriteLine($"读取图片{imagePath}异常");
                    Console.WriteLine(exp);
                    return null;
                }
            });
        }

        /// <summary>
        /// 异步从URL加载图片: 优先读取磁盘缓存, 未命中则下载并写入用户临时目录缓存
        /// (仅磁盘缓存, 不做内存缓存; 失败或为空返回null以触发默认图)
        /// </summary>
        /// <param name="url"></param>
        /// <returns></returns>
        private async Task LoadImageUrlAsync(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                IsFailed = true;
                return;
            }

            try
            {
                ServicePointManager.Expect100Continue = false;
                string cacheFile = GetCacheFilePath(url);
                bool fromCache = false;
                var data = await Task.Run(() =>
                {
                    byte[] bytes = null;
                    if (File.Exists(cacheFile))
                    {
                        try
                        {
                            bytes = File.ReadAllBytes(cacheFile);
                            fromCache = true;
                        }
                        catch (Exception exp)
                        {
                            Console.WriteLine($"读取封面缓存{url}异常");
                            Console.WriteLine(exp);
                            bytes = null;
                        }
                    }
                    if (bytes == null)
                    {
                        try
                        {
                            bytes = HttpClient.GetByteArrayAsync(url).Result;
                        }
                        catch (Exception exp)
                        {
                            Console.WriteLine($"下载封面{url}异常");
                            Console.WriteLine(exp);
                            bytes = null;
                        }
                    }
                    return bytes;
                });

                if (data == null || data.Length == 0)
                {
                    IsFailed = true;
                    return;
                }

                var image = ImageUtil.GetBitmapImage(data);
                if (image == null)
                {
                    IsFailed = true;
                    return;
                }
                if (!fromCache)
                {
                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(cacheFile));
                        File.WriteAllBytes(cacheFile, data);
                    }
                    catch (Exception exp)
                    {
                        Console.WriteLine($"写入封面缓存{url}异常");
                        Console.WriteLine(exp);
                    }
                }
                Source = image;
                IsFailed = false;
            }
            catch (Exception exp)
            {
                Console.WriteLine($"加载封面{url}异常");
                Console.WriteLine(exp);
                IsFailed = true;
            }
        }

        /// <summary>
        /// 根据URL生成磁盘缓存文件路径(以URL的SHA1哈希命名)
        /// </summary>
        /// <param name="url"></param>
        /// <returns></returns>
        private static string GetCacheFilePath(string url)
        {
            using var sha1 = SHA1.Create();
            var hash = sha1.ComputeHash(Encoding.UTF8.GetBytes(url));
            var fileName = string.Concat(hash.Select(b => b.ToString("x2")));
            return Path.Combine(CacheDirectory, fileName);
        }

        /// <summary>
        /// 异步读取文件字节
        /// </summary>
        /// <param name="byteArray"></param>
        /// <returns></returns>
        private async Task LoadImageBytesAsync(ByteArray byteArray)
        {
            Source = await Task.Run(() =>
            {
                if (null == byteArray || byteArray.IsEmpty())
                {
                    return null;
                }
                BitmapImage readedSource = null;
                try
                {
                    readedSource = ImageUtil.GetBitmapImage(byteArray.Data);
                }
                catch (Exception ex)
                {
                    Console.WriteLine("字节数组转BitmapImage异常");
                    Console.WriteLine(ex);
                }
                return readedSource;
            });
        }
    }
}
