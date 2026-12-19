using KeyValueStore.Common;

namespace KeyValueStore.Server;

public sealed class RequestHandler(KvStore store)
{
    public Response Handle(Request request)
    {
        try
        {
            return request switch
            {
                GetRequest r => store.TryGet(r.Key, out var value)
                    ? new ValueResponse(r.Key, value)
                    : new NotFoundResponse(r.Key),
                SetRequest r => Set(r),
                DeleteRequest r => store.Delete(r.Key) ? new OkResponse() : new NotFoundResponse(r.Key),
                IncrementRequest r => new CounterResponse(r.Key, store.Increment(r.Key, r.By)),
                ListRequest => new KeysResponse(store.ListKeys()),
                _ => new ErrorResponse($"Unknown request: {request.GetType().Name}."),
            };
        }
        catch (InvalidOperationException e)
        {
            return new ErrorResponse(e.Message);
        }
    }

    private OkResponse Set(SetRequest request)
    {
        store.Set(request.Key, request.Value);
        return new OkResponse();
    }
}
