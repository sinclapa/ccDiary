// <copyright file="EmailService.cs" company="CookingCode">
// Copyright (c) CookingCode. All rights reserved.
// </copyright>

namespace ccDiaryApi.Services
{
    using System.Net;
    using MailKit.Net.Smtp;
    using MailKit.Security;
    using MimeKit;
    using MimeKit.Utils;

    public class EmailService : IEmailService
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<EmailService> _logger;

        public EmailService(IConfiguration configuration, ILogger<EmailService> logger)
        {
            _configuration = configuration;
            _logger = logger;
        }

        public async Task SendInvitationAsync(string toEmail, string toName, string signInUrl)
        {
            var host = _configuration["Smtp:Host"]
                ?? throw new InvalidOperationException("Smtp:Host is not configured.");
            var portStr = _configuration["Smtp:Port"];
            var username = _configuration["Smtp:Username"]
                ?? throw new InvalidOperationException("Smtp:Username is not configured.");
            var password = _configuration["Smtp:Password"]
                ?? throw new InvalidOperationException("Smtp:Password is not configured.");
            var from = _configuration["Smtp:From"]
                ?? throw new InvalidOperationException("Smtp:From is not configured.");
            var fromName = _configuration["Smtp:FromName"] ?? "ccDiary";

            if (!int.TryParse(portStr, out var port))
            {
                port = 587;
            }

            var year = DateTime.UtcNow.Year;
            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(fromName, from));
            message.To.Add(new MailboxAddress(toName, toEmail));
            message.Subject = "You're invited to join ccDiary";

            // MimeKit names the message after the machine, which on Functions is an instance id rather
            // than a domain; spam filters count that against it.
            message.MessageId = MimeUtils.GenerateMessageId(SenderDomain(from));

            // A plain-text part beside the HTML: HTML-only mail is itself a spam signal.
            var body = new BodyBuilder
            {
                HtmlBody = BuildHtml(toName, toEmail, signInUrl, year),
                TextBody = BuildText(toName, toEmail, signInUrl, year),
            };
            message.Body = body.ToMessageBody();

            using var client = new SmtpClient();
            await client.ConnectAsync(host, port, SecureSocketOptions.StartTls);
            await client.AuthenticateAsync(username, password);
            await client.SendAsync(message);
            await client.DisconnectAsync(true);

            // No address in the log, not even masked: the caller already logs which request this was.
            _logger.LogInformation("Invitation email sent.");
        }

        internal static string SenderDomain(string from)
        {
            var at = from.LastIndexOf('@');
            return at >= 0 && at < from.Length - 1 ? from.Substring(at + 1) : "localhost";
        }

        internal static string BuildText(string displayName, string email, string signInUrl, int year) =>
            $"""
            Welcome, {displayName}

            Your request to join ccDiary has been approved.

            To get started, go to {signInUrl} and sign in with {email}.
            The first time you sign in, Microsoft will ask you to accept the invitation to ccDiary. That is expected.

            You are receiving this because you asked to join ccDiary. If that wasn't you, you can ignore this email.

            (c) {year} ccDiary
            """;

        /// <summary>Builds the invitation's HTML body.</summary>
        /// <param name="displayName">The invitee's name, as they gave it.</param>
        /// <param name="email">The address they will sign in with.</param>
        /// <param name="signInUrl">The site, where signing in accepts the invitation.</param>
        /// <param name="year">The year for the copyright line.</param>
        /// <returns>The HTML.</returns>
        internal static string BuildHtml(string displayName, string email, string signInUrl, int year)
        {
            // The display name and address come from an anonymous access request, so they are
            // encoded: raw, they would let a requester put their own markup and links in a message
            // the app sends.
            displayName = WebUtility.HtmlEncode(displayName);
            email = WebUtility.HtmlEncode(email);
            signInUrl = WebUtility.HtmlEncode(signInUrl);

            return $"""
                <!DOCTYPE html>
                <html lang="en">
                <head>
                  <meta charset="utf-8">
                  <meta name="viewport" content="width=device-width, initial-scale=1">
                  <title>You're invited to join ccDiary</title>
                </head>
                <body style="margin:0;padding:0;background-color:#f6f6fb;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,Helvetica,Arial,sans-serif;">
                  <table width="100%" cellpadding="0" cellspacing="0" style="background-color:#f6f6fb;padding:40px 16px;">
                    <tr>
                      <td align="center">
                        <table width="600" cellpadding="0" cellspacing="0" style="max-width:600px;width:100%;background-color:#ffffff;border-radius:8px;overflow:hidden;border:1px solid #ededf5;">

                          <!-- Header -->
                          <tr>
                            <td style="padding:28px 40px;border-bottom:1px solid #ededf5;">
                              <span style="font-size:22px;font-weight:700;color:#1d1d2e;letter-spacing:-0.3px;text-decoration:none;">cc</span><span style="font-size:22px;font-weight:700;color:#e05520;letter-spacing:-0.3px;">Diary</span>
                            </td>
                          </tr>

                          <!-- Body -->
                          <tr>
                            <td style="padding:40px 40px 32px;">
                              <h1 style="margin:0 0 16px;font-size:24px;color:#1d1d2e;font-weight:600;letter-spacing:-0.3px;">Welcome, {displayName}</h1>
                              <p style="margin:0 0 16px;font-size:15px;line-height:1.6;color:#4a4a5a;">
                                Your request to join <strong style="color:#1d1d2e;">ccDiary</strong> has been approved.
                              </p>
                              <p style="margin:0 0 32px;font-size:15px;line-height:1.6;color:#4a4a5a;">
                                To get started, open ccDiary and sign in with <strong style="color:#1d1d2e;">{email}</strong>.
                                The first time you sign in, Microsoft will ask you to accept the invitation to ccDiary. That is expected.
                              </p>

                              <!-- CTA Button. Desktop Outlook lays mail out with Word, which ignores
                                   padding and rounded corners on a link and shrank the button to a
                                   flat box around its text; it draws the VML shape instead. -->
                              <table cellpadding="0" cellspacing="0" role="presentation">
                                <tr>
                                  <td align="center" bgcolor="#e05520" style="background-color:#e05520;border-radius:6px;">
                                    <!--[if mso]>
                                    <v:roundrect xmlns:v="urn:schemas-microsoft-com:vml" xmlns:w="urn:schemas-microsoft-com:office:word" href="{signInUrl}" style="height:46px;v-text-anchor:middle;width:176px;" arcsize="13%" stroke="f" fillcolor="#e05520">
                                      <w:anchorlock/>
                                      <center style="color:#ffffff;font-family:'Segoe UI',Arial,sans-serif;font-size:15px;font-weight:600;">Open ccDiary</center>
                                    </v:roundrect>
                                    <![endif]-->
                                    <!--[if !mso]><!-->
                                    <a href="{signInUrl}"
                                       style="display:inline-block;padding:13px 28px;border-radius:6px;color:#ffffff;font-size:15px;font-weight:600;line-height:20px;text-decoration:none;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,Helvetica,Arial,sans-serif;letter-spacing:0.1px;">
                                      Open ccDiary
                                    </a>
                                    <!--<![endif]-->
                                  </td>
                                </tr>
                              </table>

                              <p style="margin:28px 0 0;font-size:12px;color:#9ca3af;line-height:1.6;">
                                If the button above doesn&#8217;t work, copy and paste this link into your browser:<br>
                                <a href="{signInUrl}" style="color:#e05520;word-break:break-all;">{signInUrl}</a>
                              </p>
                            </td>
                          </tr>

                          <!-- Footer -->
                          <tr>
                            <td style="padding:20px 40px;background-color:#f6f6fb;border-top:1px solid #ededf5;">
                              <p style="margin:0 0 4px;font-size:12px;color:#9ca3af;">
                                You are receiving this because you asked to join ccDiary. If that wasn&#8217;t you, you can ignore this email.
                              </p>
                              <p style="margin:0;font-size:12px;color:#c4c4d0;">
                                &#169; {year} ccDiary
                              </p>
                            </td>
                          </tr>

                        </table>
                      </td>
                    </tr>
                  </table>
                </body>
                </html>
                """;
        }
    }
}
