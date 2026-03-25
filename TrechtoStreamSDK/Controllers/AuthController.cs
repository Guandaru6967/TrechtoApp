using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.IdentityModel.Tokens;
using StreamingSDK.Application;
using StreamingSDK.Application.RequestSchema;
using StreamingSDK.Application.ResponseSchema;
using StreamingSDK.Domain.Entities;
using StreamingSDK.Domain.Interfaces;
using StreamingSDK.Domain.IRepository;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.Json;

namespace TrechtoStreamingSDK.Controllers
{

          [ApiController]
          [Route("/auth")]
          public class AuthController:ControllerBase
          {
                    public IUserRepository UserRepository { get; set; }
                    IConfiguration Configuration { get; set; }

                    readonly IMemoryCache MemoryCache;

                    public AuthController( IMemoryCache cache,IUserRepository userRepository,IConfiguration _config)
                    {
                              UserRepository = userRepository;
                              Configuration = _config;
                              MemoryCache= cache; 
                    }
                  
                    /// <summary>
                    /// Login a user
                    /// </summary>
                    /// <param name="request"></param>
                    /// <returns></returns>
                    [AllowAnonymous]
                    [HttpPost("login")]
                    public async Task<IActionResult> Login(UserLoginRequest request) 
                    {
                              Console.WriteLine(JsonSerializer.Serialize(request));
                              var memoryKey = $"user:{request.UserName}";
                              var response = new StreamSDKResponse { };
                              if (MemoryCache.TryGetValue(memoryKey, out UserLoginResponse userData))
                              {
                                        //
                                         response.Message = "Successfully logged in";
                                        response.Status = true;
                                        response.Data = response;
                                        return Ok(response);
                              }

                              IUser user = await UserRepository.GetUserbyUserName(request.UserName);
                              if (user is  null || user ==null) 
                              {
                                        user = await UserRepository.GetUserByEmail(request.UserName);
                                        if(user is null) 
                                        {
                                                  response.Message = "Invalid username,email or password";
                                                  response.Status = false;
                                                  return Ok(response);
                                                  
                                        }
                                      
                              }
                         

                              if (user.PassCode != string.Empty)
                              {
                                        if (BCrypt.Net.BCrypt.Verify(request.Password, user.PassCode))
                                        {
                                                  
                                                  response.Message = "Successfully logged in";
                                                  response.Status = true;
                                                  var jsonToken = GenerateJsonToken(user);
                                                  var data = new UserLoginResponse
                                                  {
                                                            Message = $"Welcome back {user.UserName}",
                                                            JwtToken = jsonToken,
                                                            User = new UserEntity
                                                            {
                                                                      UserName = user.UserName,
                                                                      Email = user.Email,
                                                                      EmailVerificationCode = user.EmailVerificationCode,
                                                                      Id = user.Id,
                                                                      IsVerified = user.IsVerified,
                                                                      PassCode = user.PassCode,
                                                                      Phone = user.Phone,
                                                                      ProfileUrl = user.ProfileUrl,
                                                                      Subscription = user.Subscription,
                                                                      TimeStamp = user.TimeStamp,
                                                            }
                                                  };
                                                  response.Data = data;
                                                  var cookieOptions = new CookieOptions
                                                  {
                                                            HttpOnly = true, // Prevent JavaScript access (protects against XSS)
                                                            Secure = true,   // Ensure it's sent over HTTPS
                                                            SameSite = SameSiteMode.Strict,
                                                            Expires = DateTime.UtcNow.AddHours(1)
                                                  };
                                                  Response.Cookies.Append("access_token", jsonToken, cookieOptions);
                                        }
                                        else
                                        {
                                                  response.Message = "Invalid username ,email or password";
                                                  response.Data = null;
                                        }
                              }
                              else 
                              {
                                    
                                        response.Message = "Successfully logged in";
                                        response.Status = true;
                                        var jsonToken = GenerateJsonToken(user);
                                        var data = new UserLoginResponse
                                        {
                                                  Message = $"Welcome back {user.UserName}",
                                                  JwtToken = jsonToken,
                                                  User = new UserEntity
                                                  {
                                                            UserName = user.UserName,
                                                            Email = user.Email,
                                                            EmailVerificationCode = user.EmailVerificationCode,
                                                            Id = user.Id,
                                                            IsVerified = user.IsVerified,
                                                            PassCode = user.PassCode,
                                                            Phone = user.Phone,
                                                            ProfileUrl = user.ProfileUrl,
                                                            Subscription = user.Subscription,
                                                            TimeStamp = user.TimeStamp,

                                                  }
                                        };
                                        response.Data = data;
                              }
                              return Ok(response);
                    }
                    /// <summary>
                    /// Log out a user 
                    /// </summary>
                    /// <param name="request"></param>
                    /// <returns></returns>
                    [Authorize]
                    [HttpPost("logout")]
                    public async Task <IActionResult> Logout(UserLogoutRequest request) 
                    {
                              var user = await UserRepository.GetUserbyId(request.UserId);
                                        var response=new StreamSDKResponse { };
                              return Ok(response);
                    }
                    /// <summary>
                    /// Signup a user
                    /// </summary>
                    /// <param name="request"></param>
                    /// <returns></returns>
                    [HttpPost("signup")]
                    public async Task<IActionResult> Signup(UserSignupRequest request) 
                    {
                              var userExists = await UserRepository.GetUserbyUserName(request.UserName);
                              var response=new StreamSDKResponse { };
                              if(userExists is not null)
                              {
                                        response.Message = "Username already exists";
                                        response.Status = true;
                              }
                              else 
                              {
                                        var hashedPassCode = BCrypt.Net.BCrypt.HashPassword(request.Password);
                                        var userEntity = new UserEntity
                                        {
                                                  Email = request.Email,
                                                  Id = Guid.NewGuid().ToString(),
                                                  IsVerified = false,
                                                  EmailVerificationCode = string.Empty,
                                                  Phone = request.Phone,
                                                  UserName = request.UserName,
                                                  ProfileUrl = request.ProfileUrl,
                                                  TimeStamp = DateTime.UtcNow,
                                                  Subscription = Subscription.Free,
                                                  PassCode = hashedPassCode
                                        };
                                        await UserRepository.AddUser(userEntity);
                                        response.Data = userEntity;
                                        response.Status = true;
                              }
                              return Ok(response);
                    }

                    private  string GenerateJsonToken(IUser user)
                              {
                                        var jwtSettings = Configuration.GetSection("JwtSettings");
                                        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings["SecretKey"]));
                                        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

                                        var claims = new[]
                                        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id),
            new Claim(JwtRegisteredClaimNames.UniqueName, user.UserName),
            new Claim(JwtRegisteredClaimNames.Email, user.Email),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.NameIdentifier, user.Id),
            new Claim(ClaimTypes.Role, "User")  // Add any custom claims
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
                    
          }
}
