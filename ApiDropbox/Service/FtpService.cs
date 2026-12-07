using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Web;
using FluentFTP; // Iske liye NuGet se FluentFTP install hona lazmi hai

namespace ApiDropbox.Service
{
    public class FtpService
    {
        private readonly string _host = "127.0.0.1";
        private readonly int _port = 2121;
        private readonly string _user = "admin";
        private readonly string _pass = "1234";

        private FtpClient GetClient()
        {
            // Modern syntax: Host, User, Pass, Port
            var client = new FtpClient(_host, _user, _pass, _port);

            // Naye versions mein config settings aise hoti hain
            client.Config.DataConnectionType = FtpDataConnectionType.PASV;
            client.Config.ConnectTimeout = 30000;

            return client;
        }

        // ==========================
        // ENSURE DIRECTORY EXISTS
        // ==========================
        public void EnsureDirectory(string ftpPath)
        {
            using (var client = GetClient())
            {
                client.Connect();
                string current = "";
                var parts = ftpPath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (var part in parts)
                {
                    current += "/" + part;
                    if (!client.DirectoryExists(current))
                        client.CreateDirectory(current);
                }
                client.Disconnect();
            }
        }

        // ==========================
        // DOWNLOAD DIRECTORY FROM FTP
        // ==========================
        public void DownloadDirectory(string ftpFolderPath, string localFolderPath)
        {
            using (var client = GetClient())
            {
                client.Connect();

                if (!client.DirectoryExists(ftpFolderPath))
                    throw new DirectoryNotFoundException("FTP folder not found: " + ftpFolderPath);

                DownloadDirectoryRecursive(client, ftpFolderPath, localFolderPath);

                client.Disconnect();
            }
        }

        private void DownloadDirectoryRecursive(FtpClient client, string ftpPath, string localPath)
        {
            if (!Directory.Exists(localPath))
                Directory.CreateDirectory(localPath);

            foreach (var item in client.GetListing(ftpPath))
            {
                string localItemPath = Path.Combine(localPath, item.Name);

                // FtpFileSystemObjectType ab FtpObjectType ban gaya hai
                if (item.Type == FtpObjectType.File)
                {
                    using (var fs = new FileStream(localItemPath, FileMode.Create, FileAccess.Write))
                    {
                        // FileStream ke liye DownloadStream use karein
                        client.DownloadStream(fs, item.FullName);
                    }
                }
                else if (item.Type == FtpObjectType.Directory)
                {
                    DownloadDirectoryRecursive(client, item.FullName, localItemPath);
                }
            }
        }

        // ==========================
        // DELETE DIRECTORY RECURSIVELY
        // ==========================
        public void DeleteDirectory(string ftpPath)
        {
            using (var client = GetClient())
            {
                client.Connect();
                DeleteDirectoryRecursive(client, ftpPath);
                client.Disconnect();
            }
        }

        private void DeleteDirectoryRecursive(FtpClient client, string ftpPath)
        {
            if (!client.DirectoryExists(ftpPath)) return;

            foreach (var item in client.GetListing(ftpPath))
            {
                if (item.Type == FtpObjectType.File)
                    client.DeleteFile(item.FullName);
                else if (item.Type == FtpObjectType.Directory)
                    DeleteDirectoryRecursive(client, item.FullName);
            }

            client.DeleteDirectory(ftpPath);
        }

        // ==========================
        // FILE METHODS
        // ==========================
        public void UploadFile(string localPath, string ftpPath)
        {
            using (var client = GetClient())
            {
                client.Connect();
                // FtpRemoteExists modern version mein bhi same hai
                client.UploadFile(localPath, ftpPath, FtpRemoteExists.Overwrite);
                client.Disconnect();
            }
        }

        public void DownloadFileToStream(string ftpPath, Stream outputStream)
        {
            using (var client = GetClient())
            {
                client.Connect();
                client.DownloadStream(outputStream, ftpPath);
                client.Disconnect();
            }
        }

        public void Rename(string oldPath, string newPath)
        {
            using (var client = GetClient())
            {
                client.Connect();
                if (client.FileExists(oldPath) || client.DirectoryExists(oldPath))
                    client.Rename(oldPath, newPath);
                client.Disconnect();
            }
        }

        public void CopyFile(string sourcePath, string destinationPath)
        {
            using (var client = GetClient())
            {
                client.Connect();

                using (MemoryStream ms = new MemoryStream())
                {
                    client.DownloadStream(ms, sourcePath);
                    ms.Position = 0;
                    client.UploadStream(ms, destinationPath);
                }

                client.Disconnect();
            }
        }

        public void DeleteFile(string ftpPath)
        {
            using (var client = GetClient())
            {
                client.Connect();
                if (client.FileExists(ftpPath))
                    client.DeleteFile(ftpPath);
                client.Disconnect();
            }
        }
        public void DownloadFile(string ftpPath, string localPath)
        {
            using (var client = GetClient())
            {
                client.Connect();
                using (var fs = new FileStream(localPath, FileMode.Create, FileAccess.Write))
                {
                    client.DownloadStream(fs, ftpPath);
                }
                client.Disconnect();
            }
        }
    }
}