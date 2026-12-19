"""Connect to the SimplePlanes service with the upstream kRPC client."""

import os

import krpc


def connect(
    name="sp2RPC pilot", *, address=None, port=50000, **options
) -> krpc.Connection:
    """Discover live services and their types. Close the connection when done."""
    return krpc.connect[krpc.Connection](
        name=name,
        address=address or os.environ.get("SP2_RPC_HOST", "127.0.0.1"),
        port=port,
        **options,
    )
