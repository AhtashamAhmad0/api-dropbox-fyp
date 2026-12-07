using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;

namespace ApiDropbox.Models.DTOs
{
    public class FeedbackDTO
    {
        public int user_id { get; set; }
        public string message { get; set; }
    }
}