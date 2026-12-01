using FluentValidation;
using Microsoft.EntityFrameworkCore;
using VerticalSlicesDemo.Domain.Entities;
using VerticalSlicesDemo.Domain.Entities.Junctions;
using VerticalSlicesDemo.Infrastructure.Databases;
using VerticalSlicesDemo.Infrastructure.MinimalAPIReflection;

namespace VerticalSlicesDemo.Features.Orders;

public static class CreateOrder
{
    #region Request / Response
    // ReSharper disable once ClassNeverInstantiated.Global
    public record Request(
        List<OrderItemRequest> Products,
        AddressRequest BillingAddress,
        AddressRequest DeliveryAddress
    );

    // ReSharper disable once ClassNeverInstantiated.Global
    public record OrderItemRequest(
        Guid ProductId,
        int Quantity
    );

    // ReSharper disable once ClassNeverInstantiated.Global
    public record AddressRequest(
        string StreetName,
        string HouseNumber,
        string PostalCode,
        string City,
        string Country
    );

    private record Response(Guid OrderId);
    #endregion

    #region Request Validation
    public sealed class Validator : AbstractValidator<Request>
    {
        public Validator()
        {
            RuleFor(x => x.Products)
                .NotEmpty()
                .WithMessage("At least one product is required.");

            RuleForEach(x => x.Products)
                .ChildRules(product =>
                {
                    product.RuleFor(x => x.ProductId)
                        .NotEmpty()
                        .WithMessage("Product id is required.");

                    product.RuleFor(x => x.Quantity)
                        .GreaterThan(0)
                        .WithMessage("Quantity must be greater than zero.");
                });

            RuleFor(x => x.BillingAddress)
                .NotNull()
                .ChildRules(AddressRules);

            RuleFor(x => x.DeliveryAddress)
                .NotNull()
                .ChildRules(AddressRules);
        }

        private static void AddressRules(InlineValidator<AddressRequest> address)
        {
            address.RuleFor(x => x.StreetName).NotEmpty();
            address.RuleFor(x => x.HouseNumber).NotEmpty();
            address.RuleFor(x => x.PostalCode).NotEmpty();
            address.RuleFor(x => x.City).NotEmpty();
            address.RuleFor(x => x.Country).NotEmpty();
        }
    }
    #endregion

    #region Endpoint and business logic
    public class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapPost("/customers/{customerId:Guid}/orders", Handler).WithTags("Orders");
        }

        private static async Task<IResult> Handler(
            AppDbContext dbContext,
            HttpContext httpContext,
            Guid customerId,
            Request body,
            IValidator<Request> validator
            )
        {
            // Validate incoming request
            var result = await validator.ValidateAsync(body);
            if (!result.IsValid)
            {
                return Results.ValidationProblem(result.ToDictionary());
            }

            // Get the customer
            var customer = await dbContext.Customers.FirstOrDefaultAsync(x => x.Id == customerId);
            if (customer == null)
            {
                return Results.NotFound();
            }

            // The same product listed twice becomes one line: OrderProduct's key is (OrderId, ProductId).
            var quantities = body.Products
                .GroupBy(x => x.ProductId)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Quantity));

            var products = await dbContext.Products
                .Where(x => quantities.Keys.Contains(x.Id) && x.IsActive)
                .ToDictionaryAsync(x => x.Id);

            if (products.Count != quantities.Count)
            {
                return Results.BadRequest("One or more products do not exist or are not active.");
            }

            var outOfStock = quantities
                .Where(q => products[q.Key].StockQuantity < q.Value)
                .Select(q => products[q.Key].Name)
                .ToList();

            if (outOfStock.Count > 0)
            {
                return Results.Conflict($"Not enough stock for: {string.Join(", ", outOfStock)}.");
            }

            // ponytail: read-check-write on StockQuantity, two concurrent orders can both pass the check and oversell.
            // Add a concurrency token (Npgsql xmin) on Product if that matters.
            foreach (var (productId, quantity) in quantities)
            {
                products[productId].StockQuantity -= quantity;
            }

            var newOrder = new Order
            {
                CustomerId = customer.Id,
                Customer = customer,
                TotalPrice = quantities.Sum(q => products[q.Key].Price * q.Value),
                BillingAddress = ToOrderAddress(body.BillingAddress),
                DeliveryAddress = ToOrderAddress(body.DeliveryAddress),

                // Unit price is snapshotted so later price changes do not rewrite past orders.
                OrderProducts = quantities.Select(q => new OrderProduct
                {
                    ProductId = q.Key,
                    Quantity = q.Value,
                    UnitPrice = products[q.Key].Price
                }).ToList()
            };

            dbContext.Orders.Add(newOrder);
            await dbContext.SaveChangesAsync();

            return Results.Created(
                $"{httpContext.Request.Path}/{newOrder.Id}",
                new Response(newOrder.Id));
        }

        private static OrderAddress ToOrderAddress(AddressRequest address) => new()
        {
            StreetName = address.StreetName,
            HouseNumber = address.HouseNumber,
            PostalCode = address.PostalCode,
            City = address.City,
            Country = address.Country
        };
    }
    #endregion
}
