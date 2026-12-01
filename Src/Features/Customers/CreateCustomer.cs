using FluentValidation;
using Microsoft.EntityFrameworkCore;
using VerticalSlicesDemo.Domain.Entities;
using VerticalSlicesDemo.Infrastructure.Databases;
using VerticalSlicesDemo.Infrastructure.MinimalAPIReflection;

namespace VerticalSlicesDemo.Features.Customers;

public static class CreateCustomer
{
    #region Request / Response
    // ReSharper disable once ClassNeverInstantiated.Global
    public record Request(
        string Name,
        string? MiddleName,
        string LastName,
        string Email,
        string? PhoneNumber,
        DateOnly? DateOfBirth,
        AddressRequest Address
    );

    // ReSharper disable once ClassNeverInstantiated.Global
    public record AddressRequest(
        string StreetName,
        string City,
        string HouseNumber,
        string? Addition,
        string PostalCode,
        string Country
    );

    private record Response(Guid CustomerId);
    #endregion

    #region Request Validation
    public sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.Name)
                .NotEmpty()
                .MaximumLength(100);

            RuleFor(x => x.LastName)
                .NotEmpty()
                .MaximumLength(100);

            RuleFor(x => x.Email)
                .NotEmpty()
                .EmailAddress();

            // ChildRules only runs when Address is present, so a missing address is a 400, not a NullReferenceException.
            RuleFor(x => x.Address)
                .NotNull()
                .ChildRules(address =>
                {
                    address.RuleFor(x => x.StreetName).NotEmpty();
                    address.RuleFor(x => x.City).NotEmpty();
                    address.RuleFor(x => x.HouseNumber).NotEmpty();
                    address.RuleFor(x => x.PostalCode).NotEmpty();
                    address.RuleFor(x => x.Country).NotEmpty();
                });
        }
    }
    #endregion

    #region Endpoint and business logic
    public class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapPost("/customers", Handler).WithTags("Customers");
        }

        private static async Task<IResult> Handler(
            AppDbContext dbContext,
            HttpContext httpContext,
            Request body,
            IValidator<Request> validator)
        {
            // Validate incoming request.
            var result = await validator.ValidateAsync(body);
            if (!result.IsValid)
            {
                return Results.ValidationProblem(result.ToDictionary());
            }

            // Email is unique among active customers (also enforced by a filtered unique index).
            if (await dbContext.Customers.AnyAsync(x => x.Email == body.Email))
            {
                return Results.Conflict("A customer with this email already exists.");
            }

            // Create customer
            var newCustomer = new Customer
            {
                Name = body.Name,
                MiddleName = body.MiddleName ?? string.Empty,
                LastName = body.LastName,
                Email = body.Email,
                PhoneNumber = body.PhoneNumber ?? string.Empty,
                DateOfBirth = body.DateOfBirth,

                Addresses =
                [
                    new Address
                    {
                        StreetName = body.Address.StreetName,
                        City = body.Address.City,
                        HouseNumber = body.Address.HouseNumber,
                        Addition = body.Address.Addition ?? string.Empty,
                        PostalCode = body.Address.PostalCode,
                        Country = body.Address.Country,

                        // Same address used for both
                        IsStandardDeliveryAddress = true,
                        IsStandardBillingAddress = true
                    }
                ]
            };

            // Add customer to database
            dbContext.Customers.Add(newCustomer);
            await dbContext.SaveChangesAsync();

            // Return results
            return Results.Created(
                $"{httpContext.Request.Path}/{newCustomer.Id}",
                new Response(newCustomer.Id));
        }
    }
    #endregion
}
