namespace VetPass.API.Experimentation.Domain.Model.ValueObjects;

/// <summary>
/// Product that emits an event of the tracking plan (section 8.2.8). Each
/// event belongs to exactly one product, and only that product may send it:
/// the web is used by the staff of the clinic, the mobile application by the
/// owner of the pet, and the landing page by anonymous visitors. The events of
/// the API are recorded by the API itself and are never accepted from outside.
/// </summary>
public enum Product
{
    Landing = 1,
    Web = 2,
    Mobile = 3,
    Api = 4
}
