using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;
using StreamingSDK.Application;
using StreamingSDK.Application.RequestSchema;
using StreamingSDK.Application.ResponseSchema;
using StreamingSDK.Domain.Entities;
using StreamingSDK.Domain.Interfaces;
using StreamingSDK.Domain.IRepository;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace TrechtoStreamingSDK.Controllers
{
          [IgnoreAntiforgeryToken]
          [ApiController]
          [Route("/api/clients")]
          public class ClientController : ControllerBase
          {
                    IThirdPartyRepository ClientRepository { get; set; }

                    IConfiguration Configuration {  get; set; }

                    public ClientController(IThirdPartyRepository clientRepository, IConfiguration configuration)
                    {
                              ClientRepository = clientRepository;
                              Configuration = configuration;
                    }
                    /// <summary>
                    /// Get the clients 
                    /// </summary>
                    /// <returns></returns>
                    [HttpGet("clients")]
                    [Authorize(Roles = "Admin")]
                    public async Task<ActionResult> GetClients()
                    {
                              var response = new StreamSDKResponse();
                              response.Data = await ClientRepository.GetClients();
                              response.Status = true;
                              return Ok(response);
                    }
                    /// <summary>
                    /// Create a client instance
                    /// </summary>
                    /// <param name="request"></param>
                    /// <returns></returns>
                    [HttpPost("create-client")]
                    public async Task<ActionResult> CreateClient(CreateClientRequest request) 
                    {
                              var response=new StreamSDKResponse();
                              
                              if (await ClientRepository.HasEmailOrUserName(request.Email,request.UserName)) 
                              {
                                        response.Message = $"client with email {request.Email} or username {request.UserName} already exists";
                                        return Ok(response);
                              }

                              var clientId = Guid.NewGuid().ToString();

                              var client = new ClientEntity
                              {
                                        Id = clientId,
                                        Active = true,
                                        ClientKey = Guid.NewGuid().ToString().Replace("-",""),
                                        ClientSecret = GenerateClientSecret(),
                                        Email=request.Email,
                                        UserName=request.UserName,
                                        RegistrationTimeStamp=DateTime.UtcNow
                              };

                              await ClientRepository.AddClient(client);
                              response.Status = true;
                              response.Data = client;
                              response.Message = "client successfully created.";
                              return Ok(response);
                    }
                   
                    /// <summary>
                    /// Update the  client 
                    /// </summary>
                    /// <param name="request"></param>
                    /// <returns></returns>
                    [HttpPatch("update-client")]
                    [Authorize(Roles = "Client")]
                    public async Task<ActionResult> UpdateClient(ClientUpdateRequest request) 
                    {
                              var response = new StreamSDKResponse();
                              if(request.Client is null) 
                              {
                                        response.Message = "invalid client data";
                                        return Ok(response);
                              }
                              await ClientRepository.UpdateClient(request.Client);
                              response.Status = true;
                              response.Data = request.Client;
                              response.Message = "successfully updated client data";
                              return Ok(response);
                    }
                   /// <summary>
                   /// Get a client Bearer access token
                   /// </summary>
                   /// <param name="request"></param>
                   /// <returns></returns>
                    [HttpGet("auth")]
                    public async Task<ActionResult> GetClientAccessToken([FromQuery]ClientAccessTokenRequest request)
                    {
                              var response = new StreamSDKResponse();
                              var client = await ClientRepository.GetClient(request.ClientId);
                              if (client == null)
                              {
                                        response.Message = "invalid client uuid , token id  or client secret";
                                        return Ok(response);
                              }
                              if (request.ClientId!=string.Empty)
                              {
                                        if (request.ClientId==client.ClientKey && request.ClientSecret==client.ClientSecret) 
                                        {
                                                  var accessToken= GenerateAccessToken(client);
                                                  Response.Headers.Add("access-token", accessToken);
                                                  response.Status = true;
                                                  response.Data = new ClientResponse
                                                  {
                                                            Email=client.Email,
                                                            Id=client.Id,
                                                            UserName=client.UserName,
                                                            RegistrationTimeStamp= client.RegistrationTimeStamp         ,
                                                            
                                                  };
                                                  response.Message = $"successfully created access-token for user of id {request.ClientId}";
                                                  return Ok(response);

                                        }
                                        return Ok(response);
                              }
                              return Ok(response);
                    }

                    private string GenerateAccessToken(IThirdParty client)
                    {
                              var jwtSettings = Configuration.GetSection("JwtSettings");
                              var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings["SecretKey"]));
                              var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

                              var claims = new[]
                              {
            new Claim(JwtRegisteredClaimNames.Sub, client.Id),
            new Claim(JwtRegisteredClaimNames.UniqueName, client.UserName),
            new Claim(JwtRegisteredClaimNames.Email, client.Email),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.NameIdentifier, client.Id),
            new Claim(ClaimTypes.Role, "Client")  // Add any custom claims
        };

                              var token = new JwtSecurityToken(
                                  issuer: jwtSettings["Issuer"],
                                  audience: jwtSettings["Audience"],
                                  claims: claims,
                                  expires: DateTime.UtcNow.AddMinutes(Convert.ToDouble(jwtSettings["ExpiryMinutes"])),
                                  signingCredentials: credentials
                              );

                              return new JwtSecurityTokenHandler().WriteToken(token);
                    }

                    private string GenerateClientSecret() 
                    {
                              int length = 15;
                              using (var rng = RandomNumberGenerator.Create())
                              {
                                        byte[] randomBytes = new byte[length];
                                        rng.GetBytes(randomBytes);
                                        return Convert.ToBase64String(randomBytes);
                              }
                    }

          }
}
