namespace Sink.IPFIX.Receiver
{
    using Microsoft.Extensions.Configuration;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Hosting;
    using Microsoft.Extensions.Logging;

    using NLog;
    using NLog.Extensions.Logging;

    using Sink.IPFIX.Config;
    using Sink.IPFIX.Receiver;
    using Sink.IPFIX.Services;

    using System;
    using System.Net.Sockets;

    public class Program
    {
        private static IHost? host = default!;
        private static bool isHostRunning = false;
        private static Logger logger = default!;

        private const string programName = "Sink.IPFIX.Receiver";
        public static async Task Main()
        {
            // 创建一个日志记录器，用于记录应用程序的启动和运行信息
            logger = LogManager.GetCurrentClassLogger();

            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;

            AppDomain.CurrentDomain.ProcessExit += (s, e) => {
                if (isHostRunning && host != null)
                {
                    logger.Info($"{programName} is exiting, begin to stop host ...");
                    host.StopAsync().Wait();
                    logger.Info($"{programName} is stopped");
                }
                LogManager.Shutdown();
            };

            await HostStart_AsConsole();
        }

        private static void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            if (logger != null)
            {
                logger.Fatal($"UnhandledException: {e.ExceptionObject} IsTerminating={e.IsTerminating}");
                logger.Fatal(e.ExceptionObject);
            }
        }

        private static async Task<IHost> HostStart_AsConsole()
        {
            host = BuildHost();
            logger.Info($"Begin to start up {programName} as Console ....");
            isHostRunning = true;

            var cancelTokenSource = new CancellationTokenSource();
            // 启动宿主（触发 IHostedService.StartAsync）
            await host.StartAsync(cancelTokenSource.Token);

            // 可选：阻塞主线程（避免程序立即退出）
            // 注意：如果需要响应 Ctrl+C 等终止信号，建议使用下面的生命周期监听
            logger.Info($"{programName} is running, you can press Ctrl+C to stop it ...");
            Console.CancelKeyPress += (sender, e) => {
                e.Cancel = true; // 阻止默认终止行为（允许优雅关闭）
                cancelTokenSource.Cancel();
                Task.Run(async () => {
                    await host.StopAsync(cancelTokenSource.Token); // 触发后台服务的 StopAsync
                    Environment.Exit(0); // 可选：显式退出进程
                });
            };
            // 等待宿主停止（阻塞主线程）
            await host.WaitForShutdownAsync();
            return host;
        }

        private static IHost BuildHost()
        {
            // 构建宿主（配置服务、日志、生命周期等）
            var hostBuilder = Host.CreateDefaultBuilder()
                .ConfigureAppConfiguration((hostContext, config) => {
                    // 添加 appsettings.json（可选，根据需要调整路径）
                    config.AddJsonFile("appsettings.json", optional: false, reloadOnChange: true);
                    //config.AddJsonFile("config.json", optional: false, reloadOnChange: true);
                    // 添加命令行参数（覆盖配置文件）
                    //config.AddCommandLine(args);
                });
            var host = hostBuilder.ConfigureServices((hostContext, services) => {
                // 添加自定义控制台日志服务
                services.AddLogging(loggingBuilder =>
                {
                    loggingBuilder.ClearProviders();
                    loggingBuilder.AddConfiguration(hostContext.Configuration.GetSection("Logging"));
                    loggingBuilder.AddNLog();
                });

                // 全局注册自定义类型处理器

                services.AddSingleton<TemplateSchemaService>();
                services.AddSingleton<IPFIXV10DecoderService>();
                services.AddSingleton<NetFlowV9DecoderService>();
                services.AddSingleton<BytesDecoderService>();

                services.AddHostedService<IPFIXListenerHostService>();
            })
            .Build();
            return host;
        }
    }
}
