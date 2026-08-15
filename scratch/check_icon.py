import sys

with open(r"e:\github\filebrowser-master\filebrowser.exe", "rb") as f:
    data = f.read()

if b"app.ico" in data or b"\x00\x00\x01\x00" in data:
    print("Icon resource signature detected in filebrowser.exe!")
else:
    print("No icon signature found.")
