using System;
using System.Threading.Tasks;

namespace SpotifyToGo;

internal sealed record UpdateActions(Func<Task<UpdateResult>> Check, Action<Uri> OpenDownload);
