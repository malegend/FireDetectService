using Microsoft.AspNetCore.Mvc;
using System.Runtime.CompilerServices;
using FireDetector.Utils;

namespace FireDetectService
{
    internal static class QueryExtensions
    {

        public static ActionResult ToJsonResult<T>(this QueryResult<T> obj)
        {
            return new JsonResult(obj);
        }
    }
}
