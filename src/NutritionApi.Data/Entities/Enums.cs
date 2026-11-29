namespace NutritionApi.Data.Entities;

public enum AuthProvider { Google, Apple, Email, Phone }

public enum Channel { ServerOAuth, OnDevicePush }

public enum IntegrationStatus { Pending, Active, Error, Revoked }

public enum ProductSource { User, OpenFoodFacts, UsdaFdc, Ai }

public enum OcrStatus { Pending, Processing, Done, Failed }

public enum AiJobType { Barcode, Label, Text, Voice }

public enum AiJobStatus { Queued, Processing, Done, Failed }

public enum MealType { Breakfast, Lunch, Dinner, Snack }

public enum WeightSource { Device, Manual, Health }

public enum ActivitySource { Manual, GoogleFit, AppleHealth, SamsungHealth, HuaweiHealth, Garmin, Fitbit }

public enum ExportStatus { Queued, Processing, Done, Failed }
