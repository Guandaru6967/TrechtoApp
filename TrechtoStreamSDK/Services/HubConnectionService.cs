

using StreamingSDK.Application.MediaSfuDefinitions.Responses;
using Supabase.Gotrue;

namespace TrechtoStreamingSDK.Services
{
          public class ParticipantSession 
          {
                    public bool IsWaitingRoom { get; set; } = true;
                    public string SenderTransportId { get; set; } = string.Empty;

                    public string RecvTransportId { get; set; } = string.Empty;
                    /// <summary>
                    /// 
                    /// </summary>
                    public string UserName { get; set; } = string.Empty;
                    /// <summary>
                    /// 
                    /// </summary>
                    public string UserId { get; set; }= string.Empty;
                    /// <summary>
                    /// 
                    /// </summary>
                    public string MeetingId { get; set; } = string.Empty;
                    /// <summary>
                    /// 
                    /// </summary>
                    public string ParticipantId { get;set; } = string.Empty;
                    /// <summary>
                    /// 
                    /// </summary>
                    public string ConnectionId { get; set; } = string.Empty;
                    /// <summary>
                    /// 
                    /// </summary>
                    public bool IsPresenting { get; set; } = false;
                    /// <summary>
                    /// 
                    /// </summary>
                    public string Id { get; set; } = string.Empty;


                    public ParticipantProducerTracks ProducerTracks { get; set; } = new ParticipantProducerTracks { };

                    public bool VideoEnabled { get; set; }=false;

                    public bool AudioEnabled { get; set; } = false;

                    public string Email { get; set; } = string.Empty;

                    public DateTimeOffset JoinTimeStamp { get; set; } = DateTimeOffset.Now;
          }
          public class MeetingSession 
          {
                    public string Id { get; set; } = string.Empty;
                    public string RouterRtpCapabilites { get; set; } = string.Empty;
                    public bool IsFetchingRtp { get; set; } = false;
          }

          public interface IHubConnectionService
          {
                    public List<ParticipantSession> GetMeetingPartcipants(string meetingid);
                    public Dictionary<string, List<string>> UidNames { get; set; } 
                    public List<MeetingSession> MeetingSession { get; set; }
                    /// <summary>
                    /// ConnectionID->UserID
                    /// </summary>
                     IReadOnlyList<ParticipantSession> ConnectionCollection { get; }
                    /// <summary>
                    /// 
                    /// </summary>
                    /// <param name="userid"></param>
                    /// <param name="participantid"></param>
                    /// <param name="meetingid"></param>
                    /// <returns></returns>
                    public bool HasSession(string userid, string participantid, string meetingid);
                    /// <summary>
                    /// 
                    /// </summary>
                    /// <param name="participantid"></param>
                    /// <param name="meetingid"></param>
                    /// <returns></returns>
                    public bool HasSessionByParticipantId(string participantid, string meetingid);
                   /// <summary>
                   /// 
                   /// </summary>
                   /// <param name="userId"></param>
                   /// <param name="meetingid"></param>
                   /// <returns></returns>
                    public bool HasSessionByUserId(string userId, string meetingid);
                    /// <summary>
                    /// 
                    /// </summary>
                    /// <param name="userId"></param>
                    /// <param name="connectionId"></param>
                    /// <param name="userName"></param>
                    /// <param name="participantid"></param>
                    /// <param name="meetingid"></param>
                    public void AddSession(string userId, string connectionId, string userName = "", string participantid = "", string meetingid = "");
                    /// <summary>
                    /// 
                    /// </summary>
                    /// <summary>
                    /// 
                    /// </summary>
                    /// <param name="userId"></param>
                    /// <param name="participantid"></param>
                    /// <param name="meetingid"></param>
                    /// <param name="connectionid"></param>
                    public bool RemoveSession(string userId, string participantid, string meetingid, string connectionid);
                    public void UpsertSession(ParticipantSession session);
                    /// <summary>
                    /// 
                    /// </summary>
                    /// <param name="session"></param>
                    public void UpdateSession(ParticipantSession session);
                    /// <summary>
                    /// 
                    /// </summary>
                    /// <summary>
                    /// 
                    /// </summary>
                    /// <param name="connectionid"></param>
                    /// <param name="userid"></param>
                    /// <param name="meetingid"></param>
                    /// <returns></returns>
                    public ParticipantSession? GetParticipantSession(string participantid, string meetingid);
                  
          }
          /// <summary>
          /// Hub Connection Service for managing realtime  list of connected users.
          /// </summary>
          /// 
          public class HubConnectionService: IHubConnectionService
          {
                    private readonly object connectionCollectionLock = new();
                    private readonly List<ParticipantSession> connectionCollection = new();
                    public Dictionary<string, List<string>> UidNames { get; set; } = new Dictionary<string, List<string>>();
                    public ParticipantSession? GetParticipantSession(string participantid, string meetingid)
                    {
                              lock (connectionCollectionLock)
                              {
                                        // Use the newest session if an older version of the collection
                                        // contains duplicate entries after refresh/reconnect. A stale
                                        // ConnectionId causes producer acknowledgements to disappear.
                                        return connectionCollection.LastOrDefault(x => x.ParticipantId == participantid && x.MeetingId == meetingid);
                              }
                    }

                    public List<MeetingSession> MeetingSession { get; set; } = new List<MeetingSession>();
                    public IReadOnlyList<ParticipantSession> ConnectionCollection
                    {
                              get
                              {
                                        lock (connectionCollectionLock)
                                        {
                                                  return connectionCollection.ToList();
                                        }
                              }
                    }
                    public List<ParticipantSession> GetMeetingPartcipants(string meetingid)
                    {
                              lock (connectionCollectionLock)
                              {
                                        return connectionCollection.Where(x => x.MeetingId == meetingid).ToList();
                              }
                        }
                    public void UpdateSession(ParticipantSession session) 
                    {
                              lock (connectionCollectionLock)
                              {
                                        var participantSession = connectionCollection.FirstOrDefault(x =>
                                                  x.ParticipantId == session.ParticipantId &&
                                                  x.MeetingId == session.MeetingId &&
                                                  x.ConnectionId == session.ConnectionId);
                                        if (participantSession is not null)
                                        {
                                                  connectionCollection.Remove(participantSession);
                                        }
                                        connectionCollection.Add(session);
                              }
                    }
                    public void UpsertSession(ParticipantSession session)
                    {
                              lock (connectionCollectionLock)
                              {
                                        var existingSessions = connectionCollection
                                                  .Where(x => x.ParticipantId == session.ParticipantId &&
                                                            x.MeetingId == session.MeetingId)
                                                  .ToList();
                                        foreach (var existing in existingSessions)
                                        {
                                                  connectionCollection.Remove(existing);
                                        }
                                        connectionCollection.Add(session);
                              }
                    }
                    public bool HasSession(string userid, string participantid, string meetingid)
                    {
                              lock (connectionCollectionLock)
                              {
                                        return connectionCollection.Any(x => x.UserId == userid && x.ParticipantId == participantid && x.MeetingId == meetingid);
                              }
                    }
                    public bool HasSessionByParticipantId(string participantid, string meetingid)
                    {
                              lock (connectionCollectionLock)
                              {
                                        return connectionCollection.Any(x => x.ParticipantId == participantid && x.MeetingId == meetingid);
                              }
                    }
                    public bool HasSessionByUserId(string userId,string meetingid)
                    {
                              lock (connectionCollectionLock)
                              {
                                        return connectionCollection.Any(x => x.UserId == userId && x.MeetingId == meetingid);
                              }
                    }
                    public void AddSession(string userId,string connectionId,string userName="", string participantid="",string meetingid="")
                    {
                              if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(connectionId) || string.IsNullOrWhiteSpace(participantid) || string.IsNullOrWhiteSpace(meetingid))
                              {
                                        throw new ArgumentException("A user, connection, participant, and meeting are required to register a meeting session.");
                              }

                              lock (connectionCollectionLock)
                              {
                                        var staleSessions = connectionCollection
                                                  .Where(x => x.UserId == userId && x.ParticipantId == participantid && x.MeetingId == meetingid && x.ConnectionId != connectionId)
                                                  .ToList();
                                        foreach (var stale in staleSessions)
                                        {
                                                  connectionCollection.Remove(stale);
                                        }

                                        var session = connectionCollection.FirstOrDefault(x => x.UserId == userId && x.ParticipantId == participantid && x.MeetingId == meetingid);
                                        if (session is not null)
                                        {
                                                  session.ConnectionId = connectionId;
                                                  session.UserName = userName;
                                                  session.JoinTimeStamp = DateTimeOffset.Now;
                                                  return;
                                        }

                                        connectionCollection.Add(new ParticipantSession { ConnectionId = connectionId, Id = Guid.NewGuid().ToString(), MeetingId = meetingid, ParticipantId = participantid, UserId = userId, UserName = userName });
                              }
                    }
                    public bool RemoveSession(string userId, string participantid, string meetingid, string connectionid)
                    {
                              lock (connectionCollectionLock)
                              {
                                        var session = connectionCollection.FirstOrDefault(x => x.UserId == userId && x.ParticipantId == participantid && x.MeetingId == meetingid && x.ConnectionId == connectionid);
                                        return session is not null && connectionCollection.Remove(session);
                              }
                    }
          }
}
