
using System.Diagnostics;

namespace TrechtoStreamSDK.Client.Services.Models
{
          public class ChunkedByteList
          {
                    private readonly List<byte[]> _chunks = new();
                    private int _count;

                    public int Count => _count;
                    public byte[] TakeAll(bool clearAfter = true)
                    {
                              if (_count == 0)
                                        return System.Array.Empty<byte>();

                              var result = new byte[_count];
                              int offset = 0;

                              foreach (var chunk in _chunks)
                              {
                                        Buffer.BlockCopy(chunk, 0, result, offset, chunk.Length);
                                        offset += chunk.Length;
                              }

                              if (clearAfter)
                                        Clear();

                              return result;
                    }

                    public void Clear()
                    {
                              _chunks.Clear();
                              _count = 0;
                    }
                    public void AddRange(byte[] data)
                    {
                              _chunks.Add(data);
                              _count += data.Length;
                    }

                    public byte[] Take(int n)
                    {
                              var result = new byte[n];
                              int copied = 0;

                              while (copied < n && _chunks.Count > 0)
                              {
                                        var current = _chunks[0];
                                        int toCopy = Math.Min(current.Length, n - copied);
                                        Buffer.BlockCopy(current, 0, result, copied, toCopy);

                                        copied += toCopy;
                                        if (toCopy < current.Length)
                                                  _chunks[0] = current[toCopy..];
                                        else
                                                  _chunks.RemoveAt(0);
                              }

                              _count -= n;
                              return result;
                    }
          }
          public class ListChunkBuffer
          {


                    //  public List<byte> listbuffer { get; set; } = new List<byte>();
                    public ChunkedByteList listbuffer { get; set; } = new ChunkedByteList();
                    public const int CHUNK_SIZE = 1024 * 1024; // 1MB
                    public void ClearAll()
                    {
                              listbuffer.Clear();
                    }
                    public long DataAvailable()
                    {
                              //Console.WriteLine($"Get ChunkBuffer hash code {GetHashCode()}");
                              return listbuffer.Count;
                    }
                    public bool IsDataAvailable { get => DataAvailable() > 0; }

                    public void PushChunk(byte[] data)
                    {

                              Stopwatch watch = Stopwatch.StartNew();
                              listbuffer.AddRange(data);
                              watch.Stop();
                              //   Console.WriteLine($"Executing AddRange()  took  {watch.ElapsedMilliseconds}ms");

                    }



                    public byte[] GetAllRemaining()
                    {
                              return listbuffer.TakeAll();
                    }
                    public byte[] GetNextChunk()
                    {
                              return listbuffer.Take(CHUNK_SIZE);
                    }



          }
}
