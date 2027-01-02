# BeachBuddy_API

[Beach Buddy handbook](docs/beach-buddy/index.md) · [V1 overview](docs/beach-buddy/README.md) · [Decisions](docs/beach-buddy/decisions.md) · [Roadmap](docs/beach-buddy/roadmap.md)

**Mac debugger** · Run `./run-lookout.sh` to build and launch [Beach Buddy Lookout](docs/beach-buddy/lookout.md). It starts the isolated API, shows requests from connected clients and lets you change or reset synthetic data.

**Local API** · Run `./run-local.sh` with the pinned .NET 10 SDK, then [import the Postman collection and local environment](docs/beach-buddy/local-api.md). The disposable server listens at [http://localhost:30092](http://localhost:30092). Browse [Scalar](http://localhost:30092/docs) or [export the V2 OpenAPI contract](docs/beach-buddy/openapi.md). Skip the application setup below.

**Unit tests** · Install the [.NET 10 SDK pinned in global.json](global.json) and run `dotnet test tests/BeachBuddy.UnitTests -c Test` from the repository root. Skip the application setup below. See the [testing guide](docs/beach-buddy/testing.md) for SDK selection, isolation and coverage.

A simple API that helps you have fun in the sun by monitoring the weather, manages a Beach List, and keeps track of a leader board. 

This is was my first .NET Core app used to help me learn: 
- Backend Development (obviously) 
- Working with Databases
- Push Notifications w/ Firebase 
- Twilio Integration 
- Hitting external APIs
- HTML scrapping (not proud of it) 
- Caching
- Docker

Note: In order to compile, you will need to create a class called, `APIKeys.cs` at the root of the project. Should look like this: 

```
namespace BeachBuddy
{
    public static partial class APIKeys
    {
        public const string AppSecretHeader = "<SOME_SECRET_HEADER>";
    
        public const string OpenWeatherApiKey = "<OPEN_WEATHER_API_KEY>";
        
        public const string OpenUVIndexApiKey = "<OPEN_UV_INDEX_KEY>";
 
        public const string TwilioAccoutSid = "<TWILIO_ACCOUNT_SID>";
        public const string TwilioAuthToken = "<TWILIO_AUTH_TOKEN>";
    }
}
```
