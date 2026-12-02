import { cpSync, mkdirSync } from "node:fs";
import { dirname, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const sourceDirectory = dirname(fileURLToPath(import.meta.url));
const outputDirectory = resolve(sourceDirectory, process.argv[2] ?? "dist");

mkdirSync(outputDirectory, { recursive: true });
cpSync(resolve(sourceDirectory, "public"), outputDirectory, { recursive: true });

const signalRDirectory = resolve(outputDirectory, "lib");
mkdirSync(signalRDirectory, { recursive: true });
cpSync(
  resolve(sourceDirectory, "node_modules/@microsoft/signalr/dist/browser/signalr.min.js"),
  resolve(signalRDirectory, "signalr.min.js")
);

const fontPackageDirectory = resolve(sourceDirectory, "node_modules/@fontsource-variable/manrope");
const fontOutputDirectory = resolve(outputDirectory, "fonts");
mkdirSync(fontOutputDirectory, { recursive: true });
cpSync(resolve(fontPackageDirectory, "index.css"), resolve(fontOutputDirectory, "manrope.css"));
cpSync(
  resolve(fontPackageDirectory, "files"),
  resolve(fontOutputDirectory, "files"),
  { recursive: true }
);
cpSync(resolve(fontPackageDirectory, "LICENSE"), resolve(fontOutputDirectory, "OFL.txt"));
