# quicksheet-maven

[![QuickSheet Extension](https://img.shields.io/badge/QuickSheet-Extension-blue)](https://github.com/cemheren/QuickSheet)

A [QuickSheet](https://github.com/cemheren/QuickSheet) extension that looks up Java packages on Maven Central — version, dependency snippet, publication date, and more — directly in your desktop wallpaper spreadsheet.

## Install

In any QuickSheet cell:

```
ext: github:cemheren/quicksheet-maven
```

## Usage

```
mvn: org.springframework:spring-core        → version, Maven/Gradle snippets
mvn: com.google.guava:guava                 → details for Guava
mvn: search logging                         → top 8 results for "logging"
mvn: search json parser                     → search Maven Central
```

## Output example

```
📦 org.springframework:spring-core
Version:    6.2.7
Versions:   174 total
Published:  2025-05-22
Packaging:  jar

Maven:
  <dependency>
    <groupId>org.springframework</groupId>
    <artifactId>spring-core</artifactId>
    <version>6.2.7</version>
  </dependency>

Gradle:
  implementation 'org.springframework:spring-core:6.2.7'
```

## Requirements

- .NET 9 SDK
- Internet access (Maven Central public search API — no API key required)
- [QuickSheet](https://github.com/cemheren/QuickSheet) v0.36.0+

## License

MIT
