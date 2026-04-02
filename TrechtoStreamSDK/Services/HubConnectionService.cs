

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

                    public List<MeetingSession> MeetingSession { get; set; }
                    /// <summary>
                    /// ConnectionID->UserID
                    /// </summary>
                     List<ParticipantSession> ConnectionCollection { get; set; }
                    /// <summary>
                    /// 
                    /// </summary>
                    /// <param name="userid"></param>
                    /// <param name="participantid"></param>
                    /// <returns></returns>
                    public bool HasSession(string userid, string participantid);
                    /// <summary>
                    /// 
                    /// </summary>
                    /// <param name="participantid"></param>
                    /// <returns></returns>
                    public bool HasSessionByParticipantId(string participantid);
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
                    /// <param name="sessionid"></param>
                    public void RemoveSession(string sessionid);
                    /// <summary>
                    /// 
                    /// </summary>
                    /// <param name="userId"></param>
                    /// <param name="participantid"></param>
                    /// <param name="meetingid"></param>
                    public void RemoveSession(string userId, string participantid = "", string meetingid = "");
                    /// <summary>
                    /// 
                    /// </summary>
                    /// <param name="session"></param>
                    public void UpdateSession(ParticipantSession session);
                    /// <summary>
                    /// 
                    /// </summary>
                    /// <param name="id"></param>
                    /// <returns></returns>
                    public ParticipantSession? GetSession(string id);
                    /// <summary>
                    /// 
                    /// </summary>
                    /// <param name="connectionid"></param>
                    /// <param name="userid"></param>
                    /// <returns></returns>
                    public ParticipantSession? GetSession(string connectionid, string userid = "");
                    /// <summary>
                    /// 
                    /// </summary>
                    /// <param name="userId"></param>
                    /// <param name="meetingid"></param>
                    /// <param name="participantid"></param>
                    /// <returns></returns>
                    public ParticipantSession? GetSession(string userId, string meetingid = "", string participantid = "");

                    public ParticipantSession? GetSession(string participantid , string meetingid ,bool isparticipantid);
                  
          }
          /// <summary>
          /// Hub Connection Service for managing realtime  list of connected users.
          /// </summary>
          /// 
          public class HubConnectionService: IHubConnectionService
          {
                    public ParticipantSession? GetSession(string participantid = "", string meetingid = "", bool isparticipantid = true) 
                    {
                              return ConnectionCollection.Where(x => x.ParticipantId == participantid && x.MeetingId == meetingid).FirstOrDefault();
                    }

                    public List<MeetingSession> MeetingSession { get; set; } = new List<MeetingSession>();
                    public List<ParticipantSession> ConnectionCollection { get; set; } = new List<ParticipantSession>();
                    public List<ParticipantSession> GetMeetingPartcipants(string meetingid)
                    {
                              return ConnectionCollection.Where(x => x?.MeetingId == meetingid).ToList();
                        }
                    public void UpdateSession(ParticipantSession session) 
                    {
                             var participantSession = ConnectionCollection.Where(x=>x.Id==session.Id).FirstOrDefault();
                              ConnectionCollection.Remove(participantSession);
                              ConnectionCollection.Add(session);
                    }
                    public bool HasSession(string userid,string participantid) 
                    {
                              return ConnectionCollection.Where(x => x.UserId == userid).Where(x => x.ParticipantId == participantid).Any();
                    }
                    public bool HasSessionByParticipantId(string participantid) 
                    {
                              return ConnectionCollection.Where(x => x.ParticipantId == participantid).Count() > 1;
                    }
                    public bool HasSessionByUserId(string userId,string meetingid)
                    {
                              return ConnectionCollection.Where(x => x.UserId == userId).Where(x=>x.MeetingId==meetingid).Any();
                    }
                    public void AddSession(string userId,string connectionId,string userName="", string participantid="",string meetingid="")
                    {
                              if (HasSession(userId,participantid))
                              {
                                        var session=ConnectionCollection.Where(x => x.UserId == userId).Where(x => x.ParticipantId == participantid).FirstOrDefault();
                                        session.ConnectionId = connectionId;
                              }
                              else
                              {
                                        var session = new ParticipantSession { ConnectionId=connectionId,Id=Guid.NewGuid().ToString(),MeetingId=meetingid,ParticipantId=participantid,UserId=userId,UserName=userName};
                                        ConnectionCollection.Add(session);
                              }
                    }
                    public void RemoveSession(string sessionid) 
                    {
                              var sessions = ConnectionCollection.Where(x => x.Id == sessionid);
                              if (sessions.Any()) 
                              {
                                        var session = sessions.FirstOrDefault();
                                        ConnectionCollection.Remove(session);
                              }
                    }
                    public void RemoveSession(string userId,string participantid = "" ,string meetingid="") 
                    {
                         
                              var sessions =ConnectionCollection.Where(x=>x.UserId==userId);
                              sessions= participantid != string.Empty ? sessions.Where(x => x.ParticipantId == participantid):sessions;
                              sessions = meetingid != string.Empty ? sessions.Where(x => x.MeetingId == meetingid) : sessions;
                              
                              if (sessions.Any())
                              {
                                        foreach (var session in sessions.ToList())
                                        { 
                                        ConnectionCollection.Remove(session);
                                        }
                              }
                    }
                   
                    public ParticipantSession? GetSession(string id) 
                    {
                              return ConnectionCollection.Where(x => x.Id == id).FirstOrDefault();
                    }
                    public ParticipantSession ? GetSession(string connectionid,string userid="")
                    {
                              return ConnectionCollection.Where(x => x.ConnectionId == connectionid).Where(x => userid == string.Empty ? true : x.UserId == userid).FirstOrDefault();
                    }
                    public ParticipantSession? GetSession(string userId,string meetingid="",string participantid="")
                    {
                              var session =ConnectionCollection.Where(x=>x.UserId==userId);
                              session = meetingid != string.Empty ?session.Where(x=>x.MeetingId==meetingid): session;
                              session = participantid != string.Empty ? session.Where(x => x.ParticipantId == participantid) : session;
                              return session.FirstOrDefault();
                             
                    }
          }
}
