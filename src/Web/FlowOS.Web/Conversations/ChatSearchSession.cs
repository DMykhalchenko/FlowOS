// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Conversations;

// D52-H1 (#9746; boards ChatSearch / DeskChatSearch / ChatSearchDark) — what one search inside a chat remembers while the head is a field: the text, where it was found in the WHOLE
// thread (the answer of the client, newest first) and which of the hits the screen stands on. «2 з 5» counts from the OLDEST, so the newest hit is «5 з 5» and ↑ steps back in time.
// It holds no I/O: the pane asks the client and hands the answer here.
public sealed class ChatSearchSession
{
    private IReadOnlyList<ChatSearchHit> _hits = [];
    private HashSet<Guid> _ids = [];
    private int _at;

    public string Query { get; set; } = string.Empty;

    // An answer for the text now in the field has arrived — «nothing found» may be said only then, never while the first answer is still on its way.
    public bool Answered { get; private set; }

    public int Total => _hits.Count;

    // 1 is the oldest hit; 0 when there is none.
    public int Position => Total == 0 ? 0 : Total - _at;

    public Guid? CurrentId => Total == 0 ? null : _hits[_at].MessageId;

    public DateTimeOffset? CurrentAt => Total == 0 ? null : _hits[_at].SentAt;

    public bool CanGoOlder => _at < Total - 1;

    public bool CanGoNewer => _at > 0;

    public bool IsHit(Guid messageId) => _ids.Contains(messageId);

    // A new answer starts on the newest hit — what a person looking for «the last time we said this» wants first.
    public void SetHits(IReadOnlyList<ChatSearchHit> hits)
    {
        _hits = hits;
        _ids = [.. hits.Select(h => h.MessageId)];
        _at = 0;
        Answered = true;
    }

    // The text changed and its answer has not come: the old hits describe another text and are dropped.
    public void Clear()
    {
        _hits = [];
        _ids = [];
        _at = 0;
        Answered = false;
    }

    public bool GoOlder()
    {
        if (!CanGoOlder)
            return false;

        _at++;
        return true;
    }

    public bool GoNewer()
    {
        if (!CanGoNewer)
            return false;

        _at--;
        return true;
    }
}
