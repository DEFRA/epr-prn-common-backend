# epr-prn-accreditation-back-end
The README should include the following (if they apply):

- **Description of the product** – what the service or product is, and what role this repo performs within it

- **Prerequisites** – what you need to install or configure before you can set up the repo

- **Setup process** - how to set up your local environment to work on the repo, including:

  - development tools

  - test tools

- **How to run in development** – how to locally run the application in development mode after setup

- **How to run tests** – how to run the test suite, broken into different categories if relevant (unit, integration, acceptance)

- **Contributing to the project** - what to know before you submit your first pull request (this could also be in the form of a CONTRIBUTING.md  file)

- **Licence information** – what licence the repo uses (in addition to your LICENSE file)

## Export PRNs for an organisation

`GET /api/v1/prn/export?obligationYear=2026&fields=prnNumber,tonnageValue&sort=issueDate[desc],prnNumber[asc]`

Supply the recipient organisation GUID in `X-EPR-ORGANISATION`. The assigned obligation year includes every status. The first array in the JSON stream lists the requested fields in order. Each subsequent array holds the values for one PRN. An empty year returns the header alone.

Use the exact JSON names in the [export field and sort lists](src/EPR.PRN.Backend.API/Dto/PrnExport.cs). The field list is required. The optional sort defaults to the example above, with the record ID breaking ties. Sorting does not add columns to the result. Unknown names, duplicates and unsupported directions return HTTP 400.
