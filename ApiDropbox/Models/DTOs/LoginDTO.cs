using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;

namespace ApiDropbox.Models.DTOs
{
    public class LoginDTO
    { 
        public string email { get; set; }
        public string password { get; set; }
    }
}