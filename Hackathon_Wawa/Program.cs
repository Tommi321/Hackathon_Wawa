
using Hackathon_Wawa.Api.Services;



var builder = WebApplication.CreateBuilder(args);



builder.Services.AddControllers();



builder.Services.AddCors(options =>

{

    options.AddPolicy("AllowAll", policy =>

        policy.AllowAnyOrigin()

              .AllowAnyMethod()

              .AllowAnyHeader());

});



builder.Services.AddSingleton<IReportService, InMemoryReportService>();



var app = builder.Build();



app.UseCors("AllowAll");

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();



app.Run();

