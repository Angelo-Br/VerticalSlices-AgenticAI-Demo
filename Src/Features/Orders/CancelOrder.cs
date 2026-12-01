using Microsoft.EntityFrameworkCore;
using VerticalSlicesDemo.Infrastructure.Databases;
using VerticalSlicesDemo.Infrastructure.MinimalAPIReflection;

namespace VerticalSlicesDemo.Features.Orders;

public static class CancelOrder
{
    #region Endpoint and business logic
    public class Endpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapDelete("/customers/{customerId:Guid}/orders/{orderId:Guid}", Handler).WithTags("Orders");
        }

        private static async Task<IResult> Handler(
            AppDbContext dbContext,
            Guid customerId,
            Guid orderId)
        {
            var order = await dbContext.Orders
                .Include(x => x.OrderProducts)
                .ThenInclude(x => x.Product)
                .FirstOrDefaultAsync(x => x.Id == orderId && x.CustomerId == customerId);

            if (order == null)
            {
                return Results.NotFound();
            }

            // Give the stock back that CreateOrder took.
            foreach (var line in order.OrderProducts)
            {
                line.Product.StockQuantity += line.Quantity;
            }

            // Remove is a soft delete: BaseEntityInterceptor sets DeletedAt on the order and its (cascaded) lines.
            dbContext.Orders.Remove(order);
            await dbContext.SaveChangesAsync();

            return Results.NoContent();
        }
    }
    #endregion
}
