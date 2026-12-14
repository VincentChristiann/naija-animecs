import sys

if "--cli" in sys.argv:
    sys.argv.remove("--cli")
    from .cli import main
else:
    from .client.app import main
main()
