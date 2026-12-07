using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Web.Http;

namespace ApiDropbox.Controllers.other
{
    [RoutePrefix("api/search")]
    public class SearchController : ApiController
    {
        DropboxDBEntities db = new DropboxDBEntities();
        [HttpGet]
        [Route("{user_id}")]
        public IHttpActionResult Search(int user_id, string q = "")
        {
            if (string.IsNullOrEmpty(q))
                return Ok(new { success = true, files = new object[] { }, folders = new object[] { } });

            var files = db.files
                .Where(x => x.uploader_id == user_id && x.name.Contains(q))
                .Select(x => new
                {
                    x.file_id,
                    x.name,
                    x.path,
                    x.type,
                    x.folder_id
                })
                .ToList();

            var folders = db.folders
                .Where(x => x.owner_id == user_id && x.name.Contains(q))
                .Select(x => new
                {
                    x.folder_id,
                    x.name,
                    x.path,
                    x.parent_id
                })
                .ToList();

            return Ok(new
            {
                success = true,
                files = files,
                folders = folders
            });
        }
    }
}
