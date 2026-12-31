namespace StockPilot.Application.Sales;

public sealed class CouponConflictException() : Exception(
    "The coupon changed during checkout. Reapply it or remove it before trying again.");